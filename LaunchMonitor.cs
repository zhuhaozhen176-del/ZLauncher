using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MessageBox = QidongqiPortable.LocalizedMessageBox;

namespace QidongqiPortable
{
    internal static class CrashLogExporter
    {
        public static string NewCrashReport(string gameDirectory, DateTime startedUtc)
        {
            try
            {
                var folder = Path.Combine(gameDirectory, "crash-reports");
                if (!Directory.Exists(folder)) return null;
                return Directory.GetFiles(folder, "crash-*.txt")
                    .Where(path => File.GetLastWriteTimeUtc(path) >= startedUtc.AddSeconds(-5))
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            }
            catch { return null; }
        }

        public static void Export(string output, string sessionLog, string gameDirectory,
            string version, DateTime startedUtc, int exitCode)
        {
            var fullOutput = Path.GetFullPath(output);
            var sourceFiles = new List<KeyValuePair<string, string>>();
            sourceFiles.Add(new KeyValuePair<string, string>(sessionLog, "launcher-session.log"));
            sourceFiles.Add(new KeyValuePair<string, string>(Path.Combine(gameDirectory, "logs", "latest.log"), "game-latest.log"));
            var report = NewCrashReport(gameDirectory, startedUtc);
            if (report != null) sourceFiles.Add(new KeyValuePair<string, string>(report, "crash-report.txt"));
            var notes = new StringBuilder();
            notes.AppendLine("Z启动器崩溃诊断包");
            notes.AppendLine("游戏版本: " + version);
            notes.AppendLine("退出代码: " + exitCode);
            notes.AppendLine("启动时间 UTC: " + startedUtc.ToString("u"));
            notes.AppendLine("日志可能包含用户名、文件路径或服务器地址，请检查后再分享。");

            // Never overwrite an existing export, even if the user selects the same name.
            using (var stream = new FileStream(fullOutput, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var item in sourceFiles)
                {
                    try
                    {
                        if (!File.Exists(item.Key)) { notes.AppendLine("未找到: " + item.Value); continue; }
                        var size = new FileInfo(item.Key).Length;
                        if (size > 32L * 1024 * 1024)
                        { notes.AppendLine("文件过大，未加入: " + item.Value); continue; }
                        var logEntry = archive.CreateEntry(item.Value, CompressionLevel.Optimal);
                        using (var input = new FileStream(item.Key, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var destination = logEntry.Open())
                        {
                            using (var reader = new StreamReader(input))
                            using (var writer = new StreamWriter(destination, new UTF8Encoding(false))) {
                                string line;
                                while ((line=reader.ReadLine())!=null)
                                    writer.WriteLine(System.Text.RegularExpressions.Regex.IsMatch(line,
                                        @"(?i)access[_-]?token|refresh[_-]?token|bearer |XBL3\.0|eyJ[\w-]+\.|--session\b")
                                        ? "[sensitive line omitted]" : line);
                            }
                        }
                    }
                    catch (Exception error) { notes.AppendLine("读取失败: " + item.Value + " (" + error.Message + ")"); }
                }
                var entry = archive.CreateEntry("diagnostics.txt", CompressionLevel.Optimal);
                using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                    writer.Write(notes.ToString());
            }
        }
    }

    internal sealed class LaunchMonitorForm : Form
    {
        private readonly Label status = new Label();
        private readonly Label detail = new Label();
        private readonly RichTextBox output = new RichTextBox();
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Button detailsButton = new RoundedButton();
        private readonly Button exportButton = new RoundedButton();
        private readonly Button hideButton = new RoundedButton();
        private readonly Button cancelButton = new RoundedButton();
        private Process activeProcess;
        private bool cancelled;
        private bool gameStarted;
        private readonly Timer refreshTimer = new Timer();
        private readonly Queue<string> pending = new Queue<string>();
        private readonly object gate = new object();
        private readonly StreamWriter logWriter;
        private readonly string gameDirectory;
        private readonly string version;
        private readonly DateTime startedUtc;
        private readonly string sessionLog;
        private bool completed;
        private bool expanded;
        private int exitCode = -1;
        private int linesWritten;
        public event EventHandler GameFinished;
        public event Action<string> LanLine;
        internal string LanGame, LanVersion, LanPlayer;
        internal volatile int GamePid;

        public LaunchMonitorForm(string home, string gameDir, string gameVersion)
        {
            gameDirectory = gameDir;
            version = gameVersion;
            startedUtc = DateTime.UtcNow;
            var logs = Path.Combine(home, "logs");
            Directory.CreateDirectory(logs);
            sessionLog = Path.Combine(logs, "launch-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                Guid.NewGuid().ToString("N").Substring(0, 6) + ".log");
            logWriter = new StreamWriter(new FileStream(sessionLog, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite),
                new UTF8Encoding(false));

            Text = "Z启动器 · 游戏运行";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(760, 210);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(239, 246, 253);
            Font = new Font("Microsoft YaHei UI", 9F);

            var header = new Panel { Location = new Point(0, 0), Size = new Size(760, 58),
                BackColor = Color.FromArgb(19, 105, 199) };
            header.Controls.Add(new Label { Text = "正在准备 Minecraft", Location = new Point(24, 14),
                Size = new Size(480, 30), Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White });
            Controls.Add(header);
            status.Text = "正在启动 · " + version;
            status.Location = new Point(24, 75);
            status.Size = new Size(695, 27);
            status.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            status.ForeColor = Color.FromArgb(35, 53, 74);
            Controls.Add(status);
            detail.Text = "启动日志会自动保存在启动器目录；可随时展开查看。";
            detail.Location = new Point(24, 106);
            detail.Size = new Size(700, 24);
            detail.ForeColor = Color.FromArgb(100, 119, 140);
            Controls.Add(detail);
            progress.Location = new Point(24, 138);
            progress.Size = new Size(712, 5);
            progress.Style = ProgressBarStyle.Marquee;
            Controls.Add(progress);

            detailsButton.Text = "查看详细日志";
            detailsButton.Location = new Point(24, 160);
            detailsButton.Size = new Size(135, 36);
            detailsButton.BackColor = Color.White;
            detailsButton.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            detailsButton.Click += delegate { SetExpanded(!expanded); };
            Controls.Add(detailsButton);
            exportButton.Text = "导出日志";
            exportButton.Location = new Point(171, 160);
            exportButton.Size = new Size(115, 36);
            exportButton.BackColor = Color.White;
            exportButton.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            exportButton.Click += async delegate { await ExportRequested(); };
            Controls.Add(exportButton);
            cancelButton.Text = "取消启动";
            cancelButton.Location = new Point(476, 160);
            cancelButton.Size = new Size(124, 36);
            cancelButton.BackColor = Color.White;
            cancelButton.Click += delegate
            {
                if (completed || gameStarted || cancelled) return;
                cancelled = true;
                cancelButton.Enabled = false;
                status.Text = "正在取消启动…";
                try { if (activeProcess != null && !activeProcess.HasExited) activeProcess.Kill(); } catch { }
            };
            Controls.Add(cancelButton);
            hideButton.Text = "隐藏窗口";
            hideButton.Location = new Point(612, 160);
            hideButton.Size = new Size(124, 36);
            hideButton.BackColor = Color.FromArgb(19, 105, 199);
            hideButton.ForeColor = Color.White;
            hideButton.FlatAppearance.BorderSize = 0;
            hideButton.Click += delegate { if (completed) Close(); else Hide(); };
            Controls.Add(hideButton);

            output.Location = new Point(24, 213);
            output.Size = new Size(712, 270);
            output.BackColor = Color.FromArgb(29, 39, 53);
            output.ForeColor = Color.FromArgb(226, 235, 247);
            output.Font = new Font("Consolas", 9F);
            output.BorderStyle = BorderStyle.None;
            output.ReadOnly = true;
            output.WordWrap = false;
            output.DetectUrls = false;
            output.Visible = false;
            Controls.Add(output);
            var privacy = new Label { Text = "分享日志前，请检查其中是否包含用户名、路径或服务器地址。",
                Location = new Point(24, 493), Size = new Size(700, 22),
                ForeColor = Color.FromArgb(100, 119, 140), Visible = false };
            Controls.Add(privacy);
            detailsButton.Tag = privacy;

            refreshTimer.Interval = 250;
            refreshTimer.Tick += delegate { FlushPending(); };
            refreshTimer.Start();
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (!completed && args.CloseReason == CloseReason.UserClosing)
                { args.Cancel = true; Hide(); }
            };
            FormClosed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); };
        }

        private void SetExpanded(bool show)
        {
            expanded = show;
            output.Visible = show;
            ((Control)detailsButton.Tag).Visible = show;
            ClientSize = new Size(760, show ? 530 : 210);
            detailsButton.Text = show ? "收起详细日志" : "查看详细日志";
            if (show) FlushPending();
        }

        private void QueueLine(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return;
            int pid;
            if (GamePid==0 && line.StartsWith("ZGAME_PID ") && Int32.TryParse(line.Substring(10), out pid)) {
                GamePid=pid;
                return;
            }
            var listen = LanLine;
            if (listen != null) listen(line);
            if (line.StartsWith("正在从本地启动 ", StringComparison.Ordinal) && IsHandleCreated && !IsDisposed)
                BeginInvoke((Action)(() => { gameStarted = true; cancelButton.Visible = false; }));
            if (line.StartsWith("JAVA_STATUS\t", StringComparison.Ordinal))
            {
                var message = line.Substring("JAVA_STATUS\t".Length);
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() =>
                    {
                        if (completed) return;
                        status.Text = message;
                        detail.Text = "Java 会保存在启动器的 runtimes 文件夹，后续启动直接复用。";
                        if (message.Contains("已准备好")) progress.Style = ProgressBarStyle.Marquee;
                    }));
            }
            else if (line.StartsWith("JAVA_PROGRESS\t", StringComparison.Ordinal))
            {
                var parts = line.Split('\t');
                long received, total;
                if (parts.Length == 3 && long.TryParse(parts[1], out received) &&
                    long.TryParse(parts[2], out total) && total > 0 && IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() =>
                    {
                        if (completed) return;
                        progress.Style = ProgressBarStyle.Continuous;
                        progress.Value = Math.Max(0, Math.Min(100, (int)(received * 100 / total)));
                        detail.Text = "已下载 " + (received / 1024d / 1024d).ToString("F1") + " / " +
                            (total / 1024d / 1024d).ToString("F1") + " MB；完成后自动继续启动。";
                    }));
            }
            lock (gate)
            {
                logWriter.WriteLine(line);
                if (++linesWritten % 100 == 0) logWriter.Flush();
                pending.Enqueue(line);
                while (pending.Count > 4000) pending.Dequeue();
            }
        }

        private void FlushPending()
        {
            if (IsDisposed || !expanded) return;
            var batch = new StringBuilder();
            lock (gate)
            {
                for (int i = 0; i < 100 && pending.Count > 0; i++) batch.AppendLine(pending.Dequeue());
            }
            if (batch.Length == 0) return;
            if (output.TextLength > 160000)
            { output.Clear(); output.AppendText("[旧输出已省略，完整记录仍在日志文件中]\n"); }
            output.AppendText(batch.ToString());
            output.SelectionStart = output.TextLength;
            output.ScrollToCaret();
        }

        public void Begin(ProcessStartInfo start, string session)
        {
            var process = new Process { StartInfo = start };
            activeProcess = process;
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args) { QueueLine(args.Data); };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args) { QueueLine(args.Data); };
            try
            {
                start.RedirectStandardInput = true;
                process.Start();
                process.StandardInput.WriteLine(session);
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch
            {
                process.Dispose();
                lock (gate) logWriter.Dispose();
                completed = true;
                throw;
            }
            Task.Run(() =>
            {
                int code = -1;
                try { process.WaitForExit(); code = process.ExitCode; }
                catch (Exception error) { QueueLine("启动监视失败：" + error.Message); }
                finally
                {
                    lock (gate) { logWriter.Flush(); logWriter.Dispose(); }
                    process.Dispose();
                    activeProcess = null;
                }
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)(() => Complete(code)));
            });
        }

        private async void Complete(int code)
        {
            completed = true;
            exitCode = code;
            cancelButton.Visible = false;
            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = 100;
            if (cancelled)
            {
                status.Text = "已取消启动 · " + version;
                detail.Text = "未完成的 Java 下载会保留缓存，下次启动可继续。";
                hideButton.Text = "关闭窗口";
                if (GameFinished != null) GameFinished(this, EventArgs.Empty);
                return;
            }
            var crashed = code != 0 || CrashLogExporter.NewCrashReport(gameDirectory, startedUtc) != null;
            status.Text = crashed ? "游戏异常退出 · " + version : "游戏已正常退出 · " + version;
            status.ForeColor = crashed ? Color.FromArgb(185, 55, 58) : Color.FromArgb(33, 132, 92);
            detail.Text = crashed ? "退出代码 " + code + "。可导出启动日志、游戏日志和崩溃报告。" :
                "退出代码 0。完整启动记录已保存在启动器 logs 文件夹。";
            hideButton.Text = "关闭窗口";
            FlushPending();
            if (GameFinished != null) GameFinished(this, EventArgs.Empty);
            if (!crashed) return;
            SetExpanded(true);
            if (!Visible) Show();
            WindowState = FormWindowState.Normal;
            BringToFront();
            var diagnosis = CrashAnalyzer.Analyze(sessionLog, gameDirectory, startedUtc);
            detail.Text = "已生成初步诊断；详细日志和导出选项见下方。";
            if (MessageBox.Show(this, diagnosis + "\n\n是否导出崩溃日志？分享前请检查个人信息。",
                "游戏崩溃 · 初步诊断", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                await ExportRequested();
        }

        private async Task ExportRequested()
        {
            string destination;
            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = "保存游戏诊断日志";
                dialog.Filter = "ZIP 诊断包 (*.zip)|*.zip";
                dialog.FileName = "ZLauncher-log-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                destination = dialog.FileName;
            }
            if (File.Exists(destination))
            { MessageBox.Show(this, "所选文件已经存在，请换一个文件名。", "导出日志"); return; }
            exportButton.Enabled = false;
            try
            {
                if (!completed) lock (gate) logWriter.Flush();
                await Task.Run(() => CrashLogExporter.Export(destination, sessionLog, gameDirectory,
                    version, startedUtc, exitCode));
                MessageBox.Show(this, "日志已保存到：\n" + destination, "导出完成");
            }
            catch (Exception error) { MessageBox.Show(this, "导出失败：" + error.Message, "导出日志"); }
            finally { exportButton.Enabled = true; }
        }
    }
}
