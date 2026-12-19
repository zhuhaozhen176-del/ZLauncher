using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MessageBox = QidongqiPortable.LocalizedMessageBox;

namespace QidongqiPortable
{
    internal sealed class MaintenanceResult
    {
        public string name { get; set; }
        public string root { get; set; }
        public string gameDir { get; set; }
        public string version { get; set; }
        public string source { get; set; }
        public string path { get; set; }
        public string note { get; set; }
        public string @base { get; set; }
        public int files { get; set; }
        public int count { get; set; }
        public List<string> missing { get; set; }
        public List<string> repaired { get; set; }
        public List<string> unresolved { get; set; }
    }

    internal sealed partial class MainForm
    {
        private Label maintenanceInstance;
        private TextBox maintenanceResult;
        private Button repairButton;

        private void BuildMaintenancePage(TabControl owner)
        {
            var tab = new TabPage("实例维护") { BackColor = Canvas };
            owner.TabPages.Add(tab);
            maintenanceInstance = Label("请先在启动页选择游戏实例。", 28, 25, 820);
            maintenanceInstance.Font = navigationBold;
            tab.Controls.Add(maintenanceInstance);
            var hint = Label("所有操作只作用于当前实例；导出整合包默认不包含存档，存档可单独备份。", 28, 60, 830);
            hint.ForeColor = Color.DimGray;
            tab.Controls.Add(hint);
            var copy = Button("复制实例", 28, 107, 185);
            copy.Click += async delegate { await RunMaintenanceAction("copy"); };
            tab.Controls.Add(copy);
            var export = Button("导出整合包", 228, 107, 185);
            export.Click += async delegate { await RunMaintenanceAction("export"); };
            tab.Controls.Add(export);
            var backup = Button("备份存档", 428, 107, 185);
            backup.Click += async delegate { await RunMaintenanceAction("backup"); };
            tab.Controls.Add(backup);
            var check = Button("检查缺失文件", 28, 163, 185);
            check.Click += async delegate { await RunMaintenanceAction("check"); };
            tab.Controls.Add(check);
            repairButton = Button("修复缺失文件", 228, 163, 185);
            repairButton.Click += async delegate { await RunMaintenanceAction("repair"); };
            tab.Controls.Add(repairButton);
            var notes = Label("修复优先使用本机 game-library 中的完整游戏 ZIP；没有可用资源时才联网获取官方游戏文件。\n不会自动替换模组、配置或存档，加载器专属文件可能需要重新安装加载器。", 28, 220, 840);
            notes.Size = new Size(840, 55);
            notes.ForeColor = Color.FromArgb(80, 112, 145);
            tab.Controls.Add(notes);
            maintenanceResult = new TextBox { Location = new Point(28, 290), Size = new Size(840, 287),
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Text = "选择一个实例后，可以检查文件或创建副本。", BackColor = Color.White };
            tab.Controls.Add(maintenanceResult);
            AddCard(tab, 14, 10, 890, 580);
            RefreshMaintenance();
        }

        private void RefreshMaintenance()
        {
            if (maintenanceInstance == null) return;
            maintenanceInstance.Text = selectedProfile == null ? "当前实例：未选择" :
                "当前实例：" + (selectedProfile.name ?? selectedProfile.version) + " · " + selectedProfile.version;
        }

        private string RunMaintenanceHelper(string command, string destination, string name)
        {
            var python = Path.Combine(home, "python", "python.exe");
            var script = Path.Combine(home, "instance_maintenance.py");
            if (!File.Exists(python) || !File.Exists(script))
                throw new FileNotFoundException("实例维护组件缺失，请重新解压完整启动器。", script);
            var args = QuoteCommandArg(script) + " " + QuoteCommandArg(command) + " " +
                QuoteCommandArg(GameRoot) + " " + QuoteCommandArg(GameDirectory()) + " " +
                QuoteCommandArg(SelectedVersion) + " " + QuoteCommandArg(destination) + " " + QuoteCommandArg(name);
            var start = new ProcessStartInfo(python, args) { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            string result = null, error = null;
            using (var process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (String.IsNullOrEmpty(e.Data)) return;
                    if (e.Data.StartsWith("RESULT\t")) result = e.Data.Substring(7);
                    else if (e.Data.StartsWith("ERROR\t")) error = e.Data.Substring(6);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                { if (!String.IsNullOrWhiteSpace(e.Data) && error == null) error = e.Data; };
                if (installingGamePackage) CheckOperationCancelled();
                process.Start();
                if (installingGamePackage) { activeInstallerProcess = process; if (operationCancelled) try { process.Kill(); } catch { } }
                process.BeginOutputReadLine(); process.BeginErrorReadLine();
                if (!process.WaitForExit(3600000))
                { process.Kill(); process.WaitForExit(); throw new TimeoutException("实例维护操作超时，请检查磁盘和网络。"); }
                process.WaitForExit();
                if (installingGamePackage)
                { activeInstallerProcess = null; if (operationCancelled && process.ExitCode != 0) CheckOperationCancelled(); }
                if (process.ExitCode != 0) throw new InvalidDataException(error ?? "实例维护操作失败。");
            }
            if (String.IsNullOrEmpty(result)) throw new InvalidDataException("维护组件未返回结果。");
            return result;
        }

        private async Task RunMaintenanceAction(string action)
        {
            if (selectedProfile == null || GameDirectory() == null)
            { MessageBox.Show(this, "请先在启动页选择有效的游戏实例。", "实例维护"); return; }
            if (installingGamePackage) return;
            string destination = GameLibraryDirectory;
            if (action == "copy")
            {
                using (var dialog = new FolderBrowserDialog { Description = "选择新实例的保存位置" })
                { if (dialog.ShowDialog(this) != DialogResult.OK) return; destination = dialog.SelectedPath; }
            }
            else if (action == "export" || action == "backup")
            {
                using (var dialog = new SaveFileDialog { Filter = "ZIP 压缩包 (*.zip)|*.zip", OverwritePrompt = false,
                    FileName = (selectedProfile.name ?? selectedProfile.version) + (action == "backup" ? "-存档备份.zip" : "-完整整合包.zip") })
                { if (dialog.ShowDialog(this) != DialogResult.OK) return; destination = dialog.FileName; }
                if (File.Exists(destination))
                { MessageBox.Show(this, "目标 ZIP 已存在，请选择新文件名。", "实例维护"); return; }
            }
            else if (action == "repair" && MessageBox.Show(this,
                "只补齐缺失的游戏本体与资源文件；没有本地来源时将联网下载。继续吗？",
                "修复实例", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            BeginOperation();
            repairButton.Enabled = false;
            maintenanceResult.Text = "正在" + (action == "copy" ? "复制实例" : action == "export" ? "导出整合包" :
                action == "backup" ? "备份存档" : action == "check" ? "检查游戏文件" : "修复缺失文件") + "…";
            try
            {
                var name = (selectedProfile.name ?? selectedProfile.version) + " · 副本";
                var raw = await Task.Run(() => RunMaintenanceHelper(action, destination, name));
                var result = json.Deserialize<MaintenanceResult>(raw);
                if (action == "copy")
                {
                    var profile = new GameProfile { name = result.name, root = result.root, gameDir = result.gameDir,
                        version = result.version, source = "复制实例" };
                    AddProfile(profile); SaveProfiles(); RefreshProfiles(); SelectProfile(profile);
                    maintenanceResult.Text = "已创建独立副本：\r\n" + result.root;
                }
                else if (action == "check")
                {
                    var text = new StringBuilder();
                    text.AppendLine("Minecraft " + result.@base + " · 缺失 " + result.count + " 项");
                    if (result.missing != null) foreach (var item in result.missing) text.AppendLine(item);
                    text.AppendLine(result.note);
                    maintenanceResult.Text = text.ToString();
                }
                else if (action == "repair")
                {
                    maintenanceResult.Text = "已补齐 " + (result.repaired == null ? 0 : result.repaired.Count) +
                        " 项；仍缺失 " + (result.unresolved == null ? 0 : result.unresolved.Count) + " 项。\r\n" +
                        (result.unresolved == null ? "" : String.Join("\r\n", result.unresolved.ToArray())) + "\r\n" + result.note;
                }
                else maintenanceResult.Text = "已保存 " + result.files + " 个文件：\r\n" + result.path + "\r\n" + result.note;
            }
            catch (OperationCanceledException) { maintenanceResult.Text = "操作已取消。未完成的临时文件可检查后清理。"; }
            catch (Exception error) { maintenanceResult.Text = "操作失败：" + error.Message; MessageBox.Show(this, error.Message, "实例维护"); }
            finally { EndOperation(); repairButton.Enabled = true; }
        }
    }
}
