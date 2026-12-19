using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace ZLauncherSetup
{
    internal static class InstallerTests
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static Stream Payload()
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZLauncherPayload");
            if (stream == null) throw new Exception("Missing test payload");
            return stream;
        }

        [STAThread]
        public static void Main()
        {
            string parent = Path.Combine(Directory.GetCurrentDirectory(), "ZLTest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(parent);
            try
            {
                foreach (var name in new[] { "zh-CN", "zh-TW", "zh-HK", "en-US", "ja-JP", "de-DE" })
                {
                    System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo(name);
                    SetupLanguage.Initialize();
                    bool zh = name.StartsWith("zh-");
                    Check(SetupLanguage.Chinese == zh, name);
                    using (var form = new InstallerForm())
                    {
                        Check(form.Text.Contains(zh ? "安装" : "Setup"), "Wrong title " + name);
                        foreach (System.Windows.Forms.Control control in form.Controls)
                            if (!zh) Check(!System.Text.RegularExpressions.Regex.IsMatch(control.Text, @"[\u4e00-\u9fff]"), control.Text);
                    }
                    Console.WriteLine("UI " + name + " -> " + (zh ? "zh-CN" : "en"));
                }
                string english = Path.Combine(parent, "ZLauncher");
                using (var payload = Payload())
                    InstallerEngine.Install(payload, english, InstallerEngine.StandardExe, false, msg =>
                        Check(!System.Text.RegularExpressions.Regex.IsMatch(msg, @"[\u4e00-\u9fff]"), msg));
                Check(File.ReadAllText(Path.Combine(english,"language.json")) == "{\"language\":\"en\"}", "English first run");
                var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(english, InstallerEngine.StandardExe)));
                var loc = assembly.GetType("QidongqiPortable.Localization", true);
                loc.GetMethod("Initialize").Invoke(null, new object[] {english});
                Check((bool)loc.GetProperty("IsEnglish").GetValue(null, null), "Launcher did not load English");
                System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("zh-TW");
                SetupLanguage.Initialize();
                Console.WriteLine("Fresh installation");
                string target = Path.Combine(parent, "Z启动器");
                using (var payload = Payload())
                    InstallerEngine.Install(payload, target, InstallerEngine.StandardExe, false, delegate { });
                Check(InstallerEngine.IsLauncher(Path.Combine(target, InstallerEngine.StandardExe)), "Fresh install failed");
                string settings = Path.Combine(target, "settings.json");
                string profiles = Path.Combine(target, "profiles.json");
                string hidden = Path.Combine(target, "hidden-profiles.json");
                string language = Path.Combine(target, "language.json");
                Check(File.ReadAllText(language) == "{\"language\":\"zh-CN\"}", "Chinese first run");
                loc.GetMethod("Initialize").Invoke(null, new object[] {target});
                Check(!(bool)loc.GetProperty("IsEnglish").GetValue(null, null), "Launcher did not load Chinese");
                string save = Path.Combine(target, "instances", "world", "saves", "world", "level.dat");
                string gameZip = Path.Combine(target, "game-library", "minecraft-test.zip");
                string java = Path.Combine(target, "runtimes", "java-test.bin");
                Directory.CreateDirectory(Path.GetDirectoryName(save));
                File.WriteAllText(settings, "custom settings");
                File.WriteAllText(profiles, "custom profiles");
                File.WriteAllText(hidden, "hidden entries");
                File.WriteAllText(language, "{\"language\":\"en\"}");
                File.WriteAllText(save, "saved world");
                File.WriteAllText(gameZip, "game resource");
                File.WriteAllText(java, "runtime");
                File.WriteAllText(Path.Combine(target, "launcher.py"), "old program");
                Console.WriteLine("In-place update");
                using (var payload = Payload())
                    InstallerEngine.Install(payload, target, InstallerEngine.StandardExe, true, delegate { });
                Check(File.ReadAllText(settings) == "custom settings", "Settings changed");
                Check(File.ReadAllText(profiles) == "custom profiles", "Profiles changed");
                Check(File.ReadAllText(hidden) == "hidden entries", "Hidden profiles changed");
                Check(File.ReadAllText(language) == "{\"language\":\"en\"}", "Language changed");
                Check(File.ReadAllText(save) == "saved world", "Save changed");
                Check(File.ReadAllText(gameZip) == "game resource", "Game resource changed");
                Check(File.ReadAllText(java) == "runtime", "Java runtime changed");
                Check(File.ReadAllText(Path.Combine(target, "launcher.py")) != "old program", "Program not updated");
                File.Delete(language);
                System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("ja-JP");
                SetupLanguage.Initialize();
                using (var payload = Payload())
                    InstallerEngine.Install(payload, target, InstallerEngine.StandardExe, true, delegate { });
                Check(File.ReadAllText(language) == "{\"language\":\"en\"}", "Missing preference on upgrade");
                Console.WriteLine("Running-launcher lock");
                bool blocked = false;
                using (new FileStream(Path.Combine(target, InstallerEngine.StandardExe), FileMode.Open, FileAccess.Read, FileShare.None))
                using (var payload = Payload())
                {
                    try { InstallerEngine.Install(payload, target, InstallerEngine.StandardExe, true, delegate { }); }
                    catch (IOException) { blocked = true; }
                }
                Check(blocked && File.ReadAllText(save) == "saved world", "Running launcher was not blocked safely");
                using (var fake = new MemoryStream())
                {
                    Console.WriteLine("Traversal rejection");
                    using (var archive = new ZipArchive(fake, ZipArchiveMode.Create, true))
                    using (var writer = new StreamWriter(archive.CreateEntry("../settings.json").Open(), Encoding.UTF8))
                        writer.Write("unsafe");
                    fake.Position = 0;
                    bool rejected = false;
                    try { InstallerEngine.Install(fake, Path.Combine(parent, "bad"), InstallerEngine.StandardExe, false, delegate { }); }
                    catch (InvalidDataException ex) { rejected = ex.Message.Contains("unsafe path"); }
                    Check(rejected && !File.Exists(Path.Combine(parent, "settings.json")), "Path traversal not rejected");
                }
                Console.WriteLine("Installer tests passed");
            }
            catch (Exception error)
            {
                Console.WriteLine(error.GetType().FullName + ": " + error.Message);
                throw;
            }
            finally { Directory.Delete(parent, true); }
        }
    }
}
