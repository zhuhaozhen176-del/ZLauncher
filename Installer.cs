using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.8.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.8.0.0")]
namespace ZLauncherSetup
{
    internal static class SetupLanguage
    {
        // Capture the user's Windows display language before starting background work.
        internal static bool Chinese { get; private set; }

        internal static void Initialize()
        {
            Chinese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        }

        internal static string Text(string zh, string en) { return Chinese ? zh : en; }
    }

    internal static class InstallerEngine
    {
        internal const string StandardExe = "Z启动器.exe";
        private static readonly HashSet<string> ProgramFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            StandardExe, "Agreement.zh-CN.txt", "Agreement.en.txt", "MPL-2.0.txt", "WebView2-LICENSE.txt", "WebView2-NOTICE.txt", "ZLauncher-NOTICES.txt", "Start-Launcher.bat", "README-先读我.md", "ZLauncher.ico", "ZLauncher.png",
            "Accounts.cs", "ms_account.py", "ZAccountBootstrap.java", "ZAccountBootstrap.jar", "PlayerTools.cs", "world_saves.py", "Lan.cs", "lan.py", "Qidongqi.cs", "Localization.cs", "GamePackageInstaller.cs", "CrashAnalyzer.cs", "LaunchMonitor.cs",
            "MemoryPlanner.cs", "InstanceLaunchSettings.cs", "InstanceMaintenanceUi.cs",
            "ModManagerUi.cs", "OperationProgressForm.cs", "launcher.py", "install_loader.py",
            "install_mrpack.py", "install_official.py", "install_pack.py", "instance_maintenance.py",
            "java_runtime.py", "mod_manager.py", "reliable_download.py",
            "updater.py", "LauncherUpdate.cs", "ui.html", "WebUi.cs", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll"
        };

        internal static bool IsLauncher(string selectedExe)
        {
            if (String.IsNullOrWhiteSpace(selectedExe) || !File.Exists(selectedExe)) return false;
            string name = Path.GetFileName(selectedExe);
            if (!name.Equals(StandardExe, StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("Z启动器-离线版.exe", StringComparison.OrdinalIgnoreCase)) return false;
            string dir = Path.GetDirectoryName(Path.GetFullPath(selectedExe));
            return File.Exists(Path.Combine(dir, "launcher.py")) &&
                File.Exists(Path.Combine(dir, "python", "python.exe"));
        }

        internal static string Install(Stream package, string destination, string exeName, bool updating,
            Action<string> progress)
        {
            if (package == null || !package.CanRead) throw new InvalidDataException(SetupLanguage.Text("安装资源不可读取。", "Cannot read the installation package."));
            if (exeName != StandardExe && exeName != "Z启动器-离线版.exe")
                throw new InvalidDataException(SetupLanguage.Text("旧启动器 EXE 名称不受支持。", "Unsupported launcher executable name."));
            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar);
            string parent = Path.GetDirectoryName(root);
            if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                throw new DirectoryNotFoundException(SetupLanguage.Text("请先选择已存在的安装位置。", "Choose an existing installation folder."));
            if (Directory.Exists(root) && HasReparsePoint(root))
                throw new IOException(SetupLanguage.Text("目标文件夹是快捷链接或重解析点，无法安全安装。", "Cannot install to a linked folder or reparse point."));
            if (updating)
            {
                if (!IsLauncher(Path.Combine(root, exeName)))
                    throw new InvalidDataException(SetupLanguage.Text("所选目录不是可识别的 Z 启动器；请重新选择旧版 EXE。", "Select the executable in your existing ZLauncher folder."));
            }
            else if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException(SetupLanguage.Text("全新安装目标文件夹已存在且不为空。请改选位置，或使用“更新现有启动器”。", "The destination is not empty. Choose another folder or update an existing installation."));

            // Keep staging paths short for the classic Windows MAX_PATH limit.
            string staging = Path.Combine(parent, ".zl-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            string extracted = Path.Combine(staging, "new");
            string backups = Path.Combine(staging, "backup");
            var files = new List<string>();
            var written = new List<string>();
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool rollbackFailed = false;
            try
            {
                Directory.CreateDirectory(extracted);
                Directory.CreateDirectory(backups);
                progress(SetupLanguage.Text("正在校验安装资源……", "Verifying installation files…"));
                long total = 0;
                using (var archive = new ZipArchive(package, ZipArchiveMode.Read, true))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        string relative = entry.FullName.Replace('/', '\\');
                        CheckAllowed(relative);
                        total += entry.Length;
                        if (entry.Length > 150L * 1024 * 1024 || total > 500L * 1024 * 1024)
                            throw new InvalidDataException(SetupLanguage.Text("安装资源大小异常。", "The installation package exceeds the size limit."));
                        string output = ChildPath(extracted, relative);
                        if (output.Length >= 248)
                            throw new InvalidDataException(SetupLanguage.Text("安装位置路径太长，请选择更靠近磁盘根目录的文件夹。", "The path is too long. Choose a folder closer to the drive root."));
                        Directory.CreateDirectory(Path.GetDirectoryName(output));
                        using (var source = entry.Open())
                        using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                            source.CopyTo(target);
                        files.Add(relative);
                    }
                }
                if (!files.Contains(StandardExe) || !files.Contains("launcher.py") ||
                    !files.Contains("python\\python.exe"))
                    throw new InvalidDataException(SetupLanguage.Text("安装资源缺少启动器或 Python 组件。", "The package is missing ZLauncher or Python files."));
                // Stage a first-run preference with the program files so rollback also removes it.
                if (!File.Exists(Path.Combine(root, "language.json")))
                {
                    File.WriteAllText(Path.Combine(extracted, "language.json"),
                        SetupLanguage.Text("{\"language\":\"zh-CN\"}", "{\"language\":\"en\"}"), new UTF8Encoding(false));
                    files.Add("language.json");
                }
                files.Sort(StringComparer.OrdinalIgnoreCase);
                progress(SetupLanguage.Text("正在检查旧版程序是否已关闭……", "Checking for running copies of ZLauncher…"));
                foreach (string relative in files)
                {
                    string targetRelative = relative == StandardExe ? exeName : relative;
                    string target = ChildPath(root, targetRelative);
                    if (target.Length >= 248)
                        throw new InvalidDataException(SetupLanguage.Text("安装位置路径太长，请选择更靠近磁盘根目录的文件夹。", "The path is too long. Choose a folder closer to the drive root."));
                    CheckNoReparsePoint(root, targetRelative);
                    if (!File.Exists(target)) continue;
                    using (new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    existing.Add(targetRelative);
                }
                Directory.CreateDirectory(root);
                progress(updating ? SetupLanguage.Text("正在更新程序文件，保留实例和设置……", "Updating program files and keeping your instances and settings…") : SetupLanguage.Text("正在安装启动器……", "Installing ZLauncher…"));
                foreach (string relative in files)
                {
                    string targetRelative = relative == StandardExe ? exeName : relative;
                    string target = ChildPath(root, targetRelative);
                    string source = ChildPath(extracted, relative);
                    if (targetRelative == "Start-Launcher.bat" && updating && File.Exists(target)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (existing.Contains(targetRelative))
                    {
                        string backup = ChildPath(backups, targetRelative);
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Copy(target, backup);
                    }
                    // Record before copying so a partial copy is also repaired on failure.
                    written.Add(targetRelative);
                    File.Copy(source, target, true);
                }
                string startFile = Path.Combine(root, "Start-Launcher.bat");
                if (!updating || !existing.Contains("Start-Launcher.bat"))
                    File.WriteAllText(startFile, "@echo off\r\nchcp 65001 >nul\r\ncd /d \"%~dp0\"\r\nstart \"\" \"%~dp0" + exeName + "\"\r\n", new UTF8Encoding(false));
                foreach (string dir in new[] { "game", "game-library", "instances", "runtimes" })
                    Directory.CreateDirectory(Path.Combine(root, dir));
                progress(SetupLanguage.Text("安装完成。旧数据未改动。", "Setup complete. Your existing data is unchanged."));
                return Path.Combine(root, exeName);
            }
            catch (Exception error)
            {
                for (int index = written.Count - 1; index >= 0; index--)
                {
                    string relative = written[index];
                    string target = ChildPath(root, relative);
                    try
                    {
                        if (existing.Contains(relative)) File.Copy(ChildPath(backups, relative), target, true);
                        else if (File.Exists(target)) File.Delete(target);
                    }
                    catch { rollbackFailed = true; }
                }
                if (rollbackFailed)
                    throw new IOException(SetupLanguage.Text("更新失败，自动恢复未完全成功。备份位于：", "Automatic recovery was incomplete. Backups are in: ") + backups, error);
                throw;
            }
            finally
            {
                if (!rollbackFailed)
                    try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                // The destination is deliberately not deleted: it may contain user data.
            }
        }

        private static void CheckAllowed(string relative)
        {
            if (String.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(":") ||
                relative.Split('\\').Any(part => part == "" || part == "." || part == ".."))
                throw new InvalidDataException(SetupLanguage.Text("安装资源包含不安全路径。", "The installation package contains an unsafe path."));
            if (!ProgramFiles.Contains(relative) && !relative.StartsWith("python\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(SetupLanguage.Text("安装资源包含非程序文件：", "Unexpected file in the package: ") + relative);
        }

        private static string ChildPath(string root, string relative)
        {
            string full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(SetupLanguage.Text("安装资源路径越界。", "A file path points outside the installation folder."));
            return full;
        }

        private static bool HasReparsePoint(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        private static void CheckNoReparsePoint(string root, string relative)
        {
            if (Directory.Exists(root) && HasReparsePoint(root))
                throw new IOException(SetupLanguage.Text("目标目录包含快捷链接，已停止安装。", "Setup stopped because the destination contains a link."));
            string current = root;
            string[] parts = relative.Split('\\');
            for (int index = 0; index < parts.Length - 1; index++)
            {
                current = Path.Combine(current, parts[index]);
                if (Directory.Exists(current) && HasReparsePoint(current))
                    throw new IOException(SetupLanguage.Text("目标子目录包含快捷链接，已停止安装：", "Setup stopped because a subfolder is a link: ") + current);
            }
        }
    }

    internal sealed class InstallerForm : Form
    {
        private readonly RadioButton fresh = new RadioButton();
        private readonly RadioButton update = new RadioButton();
        private readonly TextBox location = new TextBox();
        private readonly Label status = new Label();
        private readonly Button run = new Button();
        private readonly Button browse = new Button();
        private readonly Button launch = new Button();
        private string installedExe;

        public InstallerForm()
        {
            Text = SetupLanguage.Text("Z启动器 1.8.0 安装与更新", "ZLauncher 1.8.0 Setup");
            Font = new Font(SetupLanguage.Text("Microsoft YaHei UI", "Segoe UI"), 9F);
            BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(590, 360);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(new Label { Text = SetupLanguage.Text("Z启动器 1.8.0", "ZLauncher 1.8.0"), Font = new Font(Font.FontFamily, 17F, FontStyle.Bold), ForeColor = Color.FromArgb(19, 105, 199), Location = new Point(24, 18), Size = new Size(520, 42) });
            Controls.Add(new Label { Text = SetupLanguage.Text("选择安装方式。更新会保留原有游戏实例、存档、资源和设置。", "Updates keep your game instances, saves, resources and settings."), Location = new Point(25, 65), Size = new Size(530, 30) });
            fresh.Text = SetupLanguage.Text("全新安装（在选择的位置创建“Z启动器”文件夹）", "New installation (create a ZLauncher folder in the selected location)");
            fresh.Location = new Point(28, 104);
            fresh.Size = new Size(520, 26);
            fresh.Checked = true;
            Controls.Add(fresh);
            update.Text = SetupLanguage.Text("更新现有启动器（选择旧版 EXE）", "Update an existing installation (select the launcher EXE)");
            update.Location = new Point(28, 139);
            update.Size = new Size(520, 26);
            Controls.Add(update);
            Controls.Add(new Label { Text = SetupLanguage.Text("安装位置／旧版 EXE", "Install location or existing EXE"), Location = new Point(28, 184), Size = new Size(430, 26) });
            location.Location = new Point(28, 213);
            location.Size = new Size(425, 27);
            location.ReadOnly = true;
            Controls.Add(location);
            browse.Text = SetupLanguage.Text("浏览…", "Browse…");
            browse.Location = new Point(462, 210);
            browse.Size = new Size(100, 31);
            browse.Click += Browse;
            Controls.Add(browse);
            status.Location = new Point(28, 255);
            status.Size = new Size(530, 42);
            status.ForeColor = Color.FromArgb(19, 105, 199);
            status.Text = SetupLanguage.Text("安装前请关闭正在运行的旧版 Z 启动器。", "Close ZLauncher before continuing.");
            Controls.Add(status);
            run.Text = SetupLanguage.Text("开始安装", "Install");
            run.Location = new Point(428, 306);
            run.Size = new Size(134, 36);
            run.BackColor = Color.FromArgb(19, 105, 199);
            run.ForeColor = Color.White;
            run.Click += async delegate { if (installedExe == null) await RunInstallation(); else Close(); };
            Controls.Add(run);
            launch.Text = SetupLanguage.Text("启动 Z 启动器", "Open ZLauncher");
            launch.Location = new Point(275, 306);
            launch.Size = new Size(145, 36);
            launch.Visible = false;
            launch.Click += delegate { if (installedExe != null) Process.Start(installedExe); };
            Controls.Add(launch);
            fresh.CheckedChanged += delegate { location.Text = ""; run.Text = fresh.Checked ? SetupLanguage.Text("开始安装", "Install") : SetupLanguage.Text("开始更新", "Update"); };
        }

        private void Browse(object sender, EventArgs args)
        {
            if (fresh.Checked)
            {
                using (var dialog = new FolderBrowserDialog { Description = SetupLanguage.Text("选择上级目录；安装器会在其中创建“Z启动器”文件夹。", "Choose a folder. Setup will create a ZLauncher subfolder."), ShowNewFolderButton = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) location.Text = dialog.SelectedPath;
            }
            else
            {
                using (var dialog = new OpenFileDialog { Title = SetupLanguage.Text("选择旧版 Z 启动器 EXE", "Select the existing ZLauncher executable"), Filter = SetupLanguage.Text("启动器程序 (*.exe)|*.exe", "Launcher executable (*.exe)|*.exe") })
                    if (dialog.ShowDialog(this) == DialogResult.OK) location.Text = dialog.FileName;
            }
        }

        private async Task RunInstallation()
        {
            bool upgrading = update.Checked;
            string selected = location.Text.Trim();
            if (selected.Length == 0) { MessageBox.Show(this, SetupLanguage.Text("请先选择安装位置或旧版 EXE。", "Select an installation folder or an existing launcher EXE."), SetupLanguage.Text("Z启动器", "ZLauncher")); return; }
            if (upgrading && !InstallerEngine.IsLauncher(selected))
            { MessageBox.Show(this, SetupLanguage.Text("这不是可识别的旧版 Z 启动器 EXE。请选择启动器目录中的程序文件。", "Select the ZLauncher executable in your current installation folder."), SetupLanguage.Text("Z启动器", "ZLauncher")); return; }
            string root = upgrading ? Path.GetDirectoryName(Path.GetFullPath(selected)) : Path.Combine(selected, SetupLanguage.Text("Z启动器", "ZLauncher"));
            string exeName = upgrading ? Path.GetFileName(selected) : InstallerEngine.StandardExe;
            if (MessageBox.Show(this, (upgrading ? SetupLanguage.Text("更新原有程序：\n", "Update ZLauncher in:\n") : SetupLanguage.Text("全新安装到：\n", "Install ZLauncher in:\n")) + root +
                SetupLanguage.Text("\n\n实例、存档、设置和游戏资源不会被删除。继续吗？", "\n\nYour instances, saves, settings and game files will be kept. Continue?"), SetupLanguage.Text("确认安装位置", "Confirm location"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            fresh.Enabled = update.Enabled = browse.Enabled = run.Enabled = false;
            status.Text = SetupLanguage.Text("正在准备……", "Preparing…");
            IProgress<string> progress = new Progress<string>(message => status.Text = message);
            try
            {
                installedExe = await Task.Run(() =>
                {
                    using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZLauncherPayload"))
                    {
                        if (resource == null) throw new InvalidDataException(SetupLanguage.Text("安装器内未找到启动器资源。", "Launcher files are missing from the installer."));
                        return InstallerEngine.Install(resource, root, exeName, upgrading, message => progress.Report(message));
                    }
                });
                launch.Visible = true;
                run.Text = SetupLanguage.Text("完成", "Finish");
                run.Enabled = true;
                MessageBox.Show(this, SetupLanguage.Text("安装完成。\n位置：", "Setup complete.\nLocation: ") + root + SetupLanguage.Text("\n原有数据已保留。", "\nYour existing data has been preserved."), SetupLanguage.Text("Z启动器 1.8.0", "ZLauncher 1.8.0"));
            }
            catch (Exception error)
            {
                status.Text = SetupLanguage.Text("安装失败：", "Setup failed: ") + error.Message;
                MessageBox.Show(this, SetupLanguage.Text("安装失败：", "Setup failed: ") + error.Message + SetupLanguage.Text("\n旧版数据仍保留，请检查权限或关闭旧启动器后重试。", "\nCheck folder permissions and close ZLauncher before trying again."), SetupLanguage.Text("Z启动器", "ZLauncher"));
                fresh.Enabled = update.Enabled = browse.Enabled = run.Enabled = true;
            }
        }
    }

    internal static class InstallerProgram
    {
        [STAThread]
        private static void Main(string[] args)
        {
            SetupLanguage.Initialize();
            if(args.Length==3 && args[0]=="--update"){
                try{
                    string path=Path.GetFullPath(args[2]);
                    int pid=int.Parse(args[1]);
                    if(!InstallerEngine.IsLauncher(path)) throw new InvalidDataException("Invalid installation");
                    Process parent=null;
                    try{parent=Process.GetProcessById(pid);}catch(ArgumentException){}
                    if(parent!=null) using(parent){
                        if(!parent.HasExited && !String.Equals(parent.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Unexpected launcher process");
                        if(!parent.WaitForExit(60000))throw new TimeoutException("Launcher still running");
                    }
                    string dir=Path.GetDirectoryName(path);
                    using(var package=Assembly.GetExecutingAssembly().GetManifestResourceStream("ZLauncherPayload")){
                        InstallerEngine.Install(package,dir,Path.GetFileName(path),true,delegate(string s){});
                    }
                    Process.Start(new ProcessStartInfo(path){WorkingDirectory=dir});
                }catch(Exception error){
                    MessageBox.Show(SetupLanguage.Text("自动更新失败，请手动检查安装目录。","Update failed. Check the installation folder.")+" "+error.Message,"ZLauncher");
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
        }
    }
}
