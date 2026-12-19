using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MessageBox = QidongqiPortable.LocalizedMessageBox;

namespace QidongqiPortable
{
    internal sealed class ModIssue
    {
        public string file { get; set; }
        public string kind { get; set; }
        public string detail { get; set; }
    }
    internal sealed class ModScanResult
    {
        public string minecraft { get; set; }
        public string loader { get; set; }
        public List<ModIssue> issues { get; set; }
    }
    internal sealed class ModSearchHit
    {
        public string id { get; set; }
        public string title { get; set; }
        public string description { get; set; }
    }
    internal sealed class ModUpdateHit
    {
        public string file { get; set; }
        public string project { get; set; }
        public string version { get; set; }
    }
    internal sealed class ModInstallResult
    {
        public List<string> installed { get; set; }
    }

    internal sealed partial class MainForm
    {
        private string RunModHelper(string command, string query)
        {
            var python = Path.Combine(home, "python", "python.exe");
            var script = Path.Combine(home, "mod_manager.py");
            if (!File.Exists(python) || !File.Exists(script))
                throw new FileNotFoundException("模组管理组件缺失，请重新解压完整启动器。", script);
            var args = QuoteCommandArg(script) + " " + QuoteCommandArg(command) + " " +
                QuoteCommandArg(GameRoot) + " " + QuoteCommandArg(GameDirectory()) + " " +
                QuoteCommandArg(SelectedVersion) + " " + QuoteCommandArg(query ?? " ");
            var start = new ProcessStartInfo(python, args) { UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            string result = null, error = null;
            using (var process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (String.IsNullOrEmpty(e.Data)) return;
                    if (e.Data.StartsWith("RESULT\t")) result = e.Data.Substring(7);
                    if (e.Data.StartsWith("ERROR\t")) error = e.Data.Substring(6);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                { if (!String.IsNullOrWhiteSpace(e.Data) && error == null) error = e.Data; };
                if (installingGamePackage) CheckOperationCancelled();
                process.Start();
                if (installingGamePackage) { activeInstallerProcess = process; if (operationCancelled) try { process.Kill(); } catch { } }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(command == "scan" ? 120000 : 600000))
                {
                    process.Kill(); process.WaitForExit();
                    throw new TimeoutException("模组操作超时，请检查网络后重试。");
                }
                process.WaitForExit();
                if (installingGamePackage)
                { activeInstallerProcess = null; if (operationCancelled && process.ExitCode != 0) CheckOperationCancelled(); }
                if (process.ExitCode != 0) throw new InvalidDataException(error ?? "模组管理操作失败。");
            }
            if (String.IsNullOrEmpty(result)) throw new InvalidDataException("模组管理组件未返回结果。");
            return result;
        }

        private bool CanManageMods()
        {
            if (SelectedVersion.Length > 0 && GameDirectory() != null) return true;
            MessageBox.Show(this, "请先在启动页选择有效的游戏实例。", "模组管理");
            return false;
        }

        private static void ShowTextDialog(IWin32Window owner, string title, string text)
        {
            using (var dialog = new Form { Text = title, ClientSize = new Size(680, 430),
                StartPosition = FormStartPosition.CenterParent, Font = new Font("Microsoft YaHei UI", 9F) })
            {
                var box = new TextBox { Location = new Point(15, 15), Size = new Size(650, 350),
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Text = text };
                dialog.Controls.Add(box);
                var close = Button("关闭", 555, 380, 110);
                close.Click += delegate { dialog.Close(); };
                dialog.Controls.Add(close);
                dialog.ShowDialog(owner);
            }
        }

        private async Task AuditMods()
        {
            if (!CanManageMods()) return;
            try
            {
                var raw = await Task.Run(() => RunModHelper("scan", ""));
                var scan = json.Deserialize<ModScanResult>(raw);
                var message = new StringBuilder();
                message.AppendLine("Minecraft " + scan.minecraft + " · " + scan.loader);
                message.AppendLine("这是一项元数据预检查，不能代替启动时加载器的最终判断。\r\n");
                if (scan.issues == null || scan.issues.Count == 0) message.AppendLine("未发现已识别的缺失依赖或冲突。");
                else foreach (var issue in scan.issues)
                    message.AppendLine("[" + issue.kind + "] " + issue.file + "：" + issue.detail);
                pages[0].AnalysisLabel.Text = "本地检查完成：" + (scan.issues == null ? 0 : scan.issues.Count) + " 条提醒。";
                ShowTextDialog(this, "模组依赖与冲突检查", message.ToString());
            }
            catch (Exception error) { MessageBox.Show(this, "模组检查失败：" + error.Message); }
        }

        private async Task CheckModUpdates()
        {
            if (!CanManageMods()) return;
            try
            {
                pages[0].AnalysisLabel.Text = "正在查询 Modrinth 的兼容更新…";
                var raw = await Task.Run(() => RunModHelper("updates", ""));
                var updates = json.Deserialize<List<ModUpdateHit>>(raw);
                var message = new StringBuilder();
                if (updates.Count == 0) message.AppendLine("未发现可识别的兼容更新。未知来源或未收录的模组不会显示。");
                else foreach (var item in updates)
                    message.AppendLine(item.file + " → " + item.version + "（项目 " + item.project + "）");
                pages[0].AnalysisLabel.Text = "更新检查完成：" + updates.Count + " 个可识别的更新。";
                ShowTextDialog(this, "兼容模组更新", message.ToString());
            }
            catch (Exception error) { pages[0].AnalysisLabel.Text = "更新检查失败"; MessageBox.Show(this, error.Message, "模组更新"); }
        }

        private void BrowseCompatibleMods()
        {
            if (!CanManageMods()) return;
            using (var dialog = new Form { Text = "搜索兼容模组 · Modrinth", ClientSize = new Size(760, 510),
                StartPosition = FormStartPosition.CenterParent, Font = Font })
            {
                dialog.FormClosing += delegate(object sender, FormClosingEventArgs e)
                { if (installingGamePackage) e.Cancel = true; };
                var input = new TextBox { Location = new Point(18, 20), Size = new Size(560, 29) };
                dialog.Controls.Add(input);
                var results = new ListView { Location = new Point(18, 67), Size = new Size(724, 360),
                    View = View.Details, FullRowSelect = true };
                results.Columns.Add("模组", 240);
                results.Columns.Add("说明", 460);
                dialog.Controls.Add(results);
                var search = Button("搜索", 590, 18, 150);
                search.Click += async delegate
                {
                    search.Enabled = false;
                    try
                    {
                        var raw = await Task.Run(() => RunModHelper("search", input.Text.Trim()));
                        results.Items.Clear();
                        foreach (var hit in json.Deserialize<List<ModSearchHit>>(raw))
                        {
                            var row = new ListViewItem(new[] { hit.title, hit.description });
                            row.Tag = hit;
                            results.Items.Add(row);
                        }
                    }
                    catch (Exception error) { MessageBox.Show(dialog, "搜索失败：" + error.Message); }
                    finally { search.Enabled = true; }
                };
                dialog.Controls.Add(search);
                var cancelInstall = Button("取消安装", 18, 449, 135);
                cancelInstall.Size = new Size(135, 39);
                cancelInstall.Visible = false;
                cancelInstall.Click += delegate { CancelCurrentOperation(); cancelInstall.Enabled = false; };
                dialog.Controls.Add(cancelInstall);
                var install = Button("安装所选模组与必需依赖", 455, 449, 285);
                install.Size = new Size(285, 39);
                install.Click += async delegate
                {
                    if (results.SelectedItems.Count == 0) return;
                    var hit = results.SelectedItems[0].Tag as ModSearchHit;
                    if (hit == null || MessageBox.Show(dialog, "安装 “" + hit.title + "” 的当前实例兼容版本及必需依赖？\n不会覆盖现有文件。",
                        "确认安装", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    BeginOperation();
                    install.Enabled = false;
                    cancelInstall.Visible = true;
                    cancelInstall.Enabled = true;
                    try
                    {
                        var raw = await Task.Run(() => RunModHelper("install", hit.id));
                        var done = json.Deserialize<ModInstallResult>(raw);
                        RefreshContent(pages[0]);
                        MessageBox.Show(dialog, "已安装：\n" + String.Join("\n", done.installed.ToArray()));
                    }
                    catch (OperationCanceledException) { MessageBox.Show(dialog, "已取消模组安装；已完成的文件请在模组列表确认。"); }
                    catch (Exception error) { MessageBox.Show(dialog, "安装失败：" + error.Message); }
                    finally { EndOperation(); install.Enabled = true; cancelInstall.Visible = false; }
                };
                dialog.Controls.Add(install);
                dialog.ShowDialog(this);
            }
        }
    }
}
