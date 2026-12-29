using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace QidongqiPortable
{
    // Web UI shell: keeps every existing business method intact and renders the
    // approved "Swiss precision" interface (ui.html) inside a WebView2 surface.
    internal sealed partial class MainForm
    {
        private WebView2 web;
        private System.Windows.Forms.Timer webTimer;
        private bool webReady;
        private string lastPushedState;

        [DllImport("user32.dll", EntryPoint = "ReleaseCapture")]
        private static extern bool WebUiReleaseCapture();
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr WebUiSendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void InitializeWebUi()
        {
            json.MaxJsonLength = int.MaxValue;
            foreach (Control control in Controls) control.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(1366, 820);
            // Hidden WinForms ListViews do not populate SelectedItems until
            // their handles exist. Both lists still drive native selection events.
            var versionsHandle = officialList.Handle;
            var packagesHandle = packageList.Handle;
            web = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(web);
            web.BringToFront();
            webTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            webTimer.Tick += delegate { if (webReady && !IsDisposed && WindowState != FormWindowState.Minimized && Visible) PushState(false); };
            webTimer.Start();
            FormClosed += delegate
            {
                webReady = false;
                if (webTimer != null) { webTimer.Stop(); webTimer.Dispose(); }
            };
            InitWeb();
        }

        private async void InitWeb()
        {
            try
            {
                var userData = Path.Combine(home, ".webview2");
                var environment = await CoreWebView2Environment.CreateAsync(null, userData, null);
                await web.EnsureCoreWebView2Async(environment);
                var settings = web.CoreWebView2.Settings;
                settings.AreDevToolsEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.AreDefaultContextMenusEnabled = false;
                settings.AreBrowserAcceleratorKeysEnabled = false;
                settings.IsZoomControlEnabled = false;
                web.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                    try
                    {
                        if (args.Uri != null && (args.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            args.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                            Process.Start(args.Uri);
                    }
                    catch { /* Opening the system browser is best effort. */ }
                };
                var localPage = new Uri(Path.Combine(home, "ui.html")).AbsoluteUri;
                web.CoreWebView2.NavigationStarting += (s,e) => { if(!new Uri(localPage).Equals(new Uri(e.Uri))) e.Cancel=true; };
                web.CoreWebView2.WebMessageReceived += OnWebMessage;
                web.CoreWebView2.NavigationCompleted += delegate
                {
                    webReady = true;
                    PushState(true);
                    try { File.WriteAllText(Path.Combine(home, "webui.log"), "OK " + DateTime.Now.ToString("s"), Encoding.UTF8); }
                    catch { }
                };
                web.CoreWebView2.Navigate(new Uri(Path.Combine(home, "ui.html")).AbsoluteUri);
            }
            catch (Exception error)
            {
                try { File.WriteAllText(Path.Combine(home, "webui.log"), "FAIL " + error.Message, Encoding.UTF8); }
                catch { }
                RestoreLegacyUi();
                MessageBox.Show(this, "无法初始化新版界面（需要 Microsoft Edge WebView2 Runtime）。\n已回退到经典界面。\n\n" +
                    error.Message, "界面初始化");
            }
        }

        private async void RestoreLegacyUi()
        {
            webReady = false;
            if (webTimer != null) { webTimer.Stop(); webTimer.Dispose(); webTimer = null; }
            if (web != null) { Controls.Remove(web); web.Dispose(); web = null; }
            FormBorderStyle = FormBorderStyle.FixedSingle;
            ClientSize = new Size(1110, 700);
            foreach (Control control in Controls) control.Visible = true;
            if(!checkedAccount) { checkedAccount=true; await AccountAction("restore"); }
        }

        private static string ArgString(Dictionary<string, object> args, string key)
        {
            object value;
            return args.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
        }

        private static int ArgInt(Dictionary<string, object> args, string key, int fallback)
        {
            object value;
            if (!args.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value); } catch { return fallback; }
        }

        private static bool ArgBool(Dictionary<string, object> args, string key)
        {
            object value;
            return args.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        private async void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if(!new Uri(Path.Combine(home,"ui.html")).Equals(new Uri(args.Source))) return;
            Dictionary<string, object> message = null;
            try { message = json.Deserialize<Dictionary<string, object>>(args.TryGetWebMessageAsString()); }
            catch { return; }
            if (message == null) return;
            // Return from WebView2 before opening a native modal dialog.
            var cmd = ArgString(message, "cmd");
            if(applyingUpdate) return;
            if (cmd == "officialDownload" || cmd == "createInstance" || cmd == "world")
            {
                await Task.Yield();
                if (IsDisposed || !Enabled) return;
            }
            try
            {
                if(worldBusy && (cmd=="deleteProfile" || cmd=="maint" || cmd=="importPack" || cmd=="showLan")){
                    Toast("请等待存档操作完成 / Save operation in progress"); return;
                }
                switch (cmd)
                {
                    case "ready":
                        PushState(true);
                        if(!checkedAccount) { checkedAccount=true; await AccountAction("restore"); }
                        break;
                    case "launcherUpdate": await UpdateCommand(message); break;
                    case "agreement":
                        await Task.Yield();
                        if(!IsDisposed && Enabled) FirstRun.ShowAgreement(home,this);
                        break;
                    case "account":
                        await Task.Yield();
                        if(!IsDisposed && Enabled) await AccountAction(account.game==null ? "login" : "logout");
                        break;
                    case "win:drag":
                        WebUiReleaseCapture();
                        WebUiSendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                        break;
                    case "win:min": WindowState = FormWindowState.Minimized; break;
                    case "win:max":
                        if (WindowState == FormWindowState.Normal)
                        {
                            MaximizedBounds = Screen.FromControl(this).WorkingArea;
                            WindowState = FormWindowState.Maximized;
                        }
                        else WindowState = FormWindowState.Normal;
                        break;
                    case "win:close": Close(); break;
                    case "launch": StartGame(); break;
                    case "setName":
                        var playerName = ArgString(message, "name");
                        nameBox.Text = playerName.Length > 16 ? playerName.Substring(0, 16) : playerName;
                        break;
                    case "selectProfile":
                        var profileIndex = ArgInt(message, "i", -1);
                        if (profileIndex >= 0 && profileIndex < profiles.Count) SelectProfile(profiles[profileIndex]);
                        break;
                    case "deleteProfile":
                        var deleteIndex = ArgInt(message, "i", -1);
                        if (deleteIndex >= 0 && deleteIndex < profiles.Count) DeleteProfile(profiles[deleteIndex]);
                        break;
                    case "instanceSettings": EditInstanceLaunchSettings(); break;
                    case "newGame": tabs.SelectedIndex = 1; SetLibraryMode(true); break;
                    case "importPack": await ImportPack(); break;
                    case "scanVersions":
                        RevealHiddenProfilesForRoot(GameRoot);
                        ScanVersions();
                        break;
                    case "browseRoot":
                        using (var dialog = new FolderBrowserDialog())
                        {
                            dialog.Description = "选择包含 versions 的 .minecraft 根目录";
                            if (Directory.Exists(GameRoot)) dialog.SelectedPath = GameRoot;
                            if (dialog.ShowDialog(this) == DialogResult.OK)
                            {
                                rootBox.Text = dialog.SelectedPath;
                                RevealHiddenProfilesForRoot(GameRoot);
                                ScanVersions();
                            }
                        }
                        break;
                    case "setVersion":
                        var version = ArgString(message, "v");
                        if (versionBox.Items.Contains(version)) versionBox.SelectedItem = version;
                        break;
                    case "setMemMode":
                        if (ArgBool(message, "custom")) customMemory.Checked = true;
                        else automaticMemory.Checked = true;
                        break;
                    case "setMemMb":
                        var mb = ArgInt(message, "mb", (int)memoryMbBox.Value);
                        memoryMbBox.Value = Math.Max(memoryMbBox.Minimum, Math.Min(memoryMbBox.Maximum, mb));
                        break;
                    case "setRes":
                        customResolution.Checked = ArgBool(message, "custom");
                        var width = ArgInt(message, "w", (int)widthBox.Value);
                        var height = ArgInt(message, "h", (int)heightBox.Value);
                        widthBox.Value = Math.Max(widthBox.Minimum, Math.Min(widthBox.Maximum, width));
                        heightBox.Value = Math.Max(heightBox.Minimum, Math.Min(heightBox.Maximum, height));
                        break;
                    case "refreshPackages": await RefreshGamePackages(); break;
                    case "openLibraryFolder":
                        Directory.CreateDirectory(GameLibraryDirectory);
                        Process.Start("explorer.exe", GameLibraryDirectory);
                        break;
                    case "selectPackage":
                        var packageIndex = ArgInt(message, "i", -1);
                        if (packageIndex >= 0 && packageIndex < packageList.Items.Count)
                        {
                            packageList.Items[packageIndex].Selected = true;
                            packageList.Items[packageIndex].Focused = true;
                        }
                        break;
                    case "setPackageVersion":
                        var packageVersion = ArgString(message, "v");
                        if (packageVersionBox.Items.Contains(packageVersion)) packageVersionBox.SelectedItem = packageVersion;
                        break;
                    case "setInstanceName": instanceNameBox.Text = ArgString(message, "t"); break;
                    case "setInstanceLocation": instanceLocationBox.Text = ArgString(message, "t"); break;
                    case "browseInstanceLocation":
                    case "browseDefaultLocation":
                        using (var dialog = new FolderBrowserDialog())
                        {
                            dialog.Description = "选择新实例的默认保存文件夹";
                            dialog.ShowNewFolderButton = true;
                            var preferred = instanceLocationBox.Text.Trim();
                            dialog.SelectedPath = Directory.Exists(preferred) ? preferred :
                                Directory.Exists(DefaultInstancesDirectory) ? DefaultInstancesDirectory : home;
                            if (dialog.ShowDialog(this) == DialogResult.OK) instanceLocationBox.Text = dialog.SelectedPath;
                        }
                        break;
                    case "setLoader":
                        var loaderIndex = ArgInt(message, "i", 0);
                        if (loaderIndex >= 0 && loaderIndex < loaderBox.Items.Count) loaderBox.SelectedIndex = loaderIndex;
                        break;
                    case "setLoaderVersion":
                        var loaderVersion = ArgString(message, "v");
                        if (loaderVersionBox.Items.Contains(loaderVersion)) loaderVersionBox.SelectedItem = loaderVersion;
                        break;
                    case "setFabricApi": fabricApiCheck.Checked = ArgBool(message, "on"); break;
                    case "setFabricApiVersion":
                        var apiVersion = ArgString(message, "v");
                        if (fabricApiVersionBox.Items.Contains(apiVersion)) fabricApiVersionBox.SelectedItem = apiVersion;
                        break;
                    case "createInstance": await CreateGameInstance(); break;
                    case "libMode": SetLibraryMode(ArgBool(message, "official")); break;
                    case "officialLoad": await LoadOfficialVersions(); break;
                    case "officialSearch": officialSearch.Text = ArgString(message, "q"); break;
                    case "officialType":
                        var typeIndex = ArgInt(message, "i", 0);
                        if (typeIndex >= 0 && typeIndex < officialType.Items.Count) officialType.SelectedIndex = typeIndex;
                        break;
                    case "selectOfficial":
                        var officialId = ArgString(message, "id");
                        foreach (ListViewItem row in officialList.Items)
                        {
                            var official = row.Tag as OfficialVersion;
                            row.Selected = official != null && official.id == officialId;
                        }
                        UpdateOfficialSelection();
                        break;
                    case "world": await WorldAction(message); break;
                    case "bgDownload": await BackgroundGame(ArgString(message,"id")); break;
                    case "bgCancel":
                        bgCancel=true;
                        try { var p=bgProcess; if(p!=null && !p.HasExited)p.Kill(); }catch(InvalidOperationException){}
                        break;
                    case "officialDownload":
                        if(bgRunning) {Toast("请加入后台队列 / Use the background queue");break;}
                        var requested = ArgString(message, "id");
                        if (String.IsNullOrWhiteSpace(requested) || !ArgBool(message, "confirmed"))
                        { Toast("请重新选择版本并确认下载。"); break; }
                        if(localVersionIds.Contains(requested)) {await DownloadOfficialVersion(requested);break;}
                        await DownloadOfficialVersion(requested);
                        ToolEvent("downloadEvent",new {id=requested,foreground=true,
                            state=localVersionIds.Contains(requested)?"success":officialStatus.Text.Contains("取消")?"cancelled":"error",
                            detail=officialStatus.Text});
                        break;
                    case "contentTab":
                        var tabIndex = ArgInt(message, "tab", 2);
                        if (tabIndex >= 2 && tabIndex <= 5)
                        {
                            tabs.SelectedIndex = tabIndex;
                            if (tabIndex <= 4) RefreshContent(pages[tabIndex - 2]);
                            else RefreshMaintenance();
                        }
                        break;
                    case "contentSearch":
                        var searchTab = ArgInt(message, "tab", 0);
                        if (searchTab >= 0 && searchTab < pages.Count) pages[searchTab].Search.Text = ArgString(message, "q");
                        break;
                    case "contentRefresh":
                        var refreshTab = ArgInt(message, "tab", 0);
                        if (refreshTab >= 0 && refreshTab < pages.Count) RefreshContent(pages[refreshTab]);
                        break;
                    case "contentImport":
                        var importTab = ArgInt(message, "tab", 0);
                        if (importTab >= 0 && importTab < pages.Count) ImportFiles(pages[importTab]);
                        break;
                    case "contentOpen":
                        var openTab = ArgInt(message, "tab", 0);
                        if (openTab >= 0 && openTab < pages.Count) OpenFolder(pages[openTab]);
                        break;
                    case "contentReveal":
                        var revealTab = ArgInt(message, "tab", 0);
                        var revealIndex = ArgInt(message, "i", -1);
                        if (revealTab >= 0 && revealTab < pages.Count &&
                            revealIndex >= 0 && revealIndex < pages[revealTab].List.Items.Count)
                        {
                            var path = pages[revealTab].List.Items[revealIndex].Tag as string;
                            if (!String.IsNullOrEmpty(path) && File.Exists(path))
                                Process.Start("explorer.exe", "/select,\"" + path + "\"");
                        }
                        break;
                    case "contentDrop":
                        var dropTab = ArgInt(message, "tab", 0);
                        var rawPaths = message.ContainsKey("paths") ? message["paths"] as object[] : null;
                        if (dropTab >= 0 && dropTab < pages.Count && rawPaths != null && rawPaths.Length > 0)
                            ImportPaths(pages[dropTab], rawPaths.Select(Convert.ToString).ToArray());
                        break;
                    case "auditMods": await AuditMods(); break;
                    case "checkUpdates": await CheckModUpdates(); break;
                    case "browseMods": BrowseCompatibleMods(); break;
                    case "exportLan": PrepareLan(false); break;
                    case "maint": await RunMaintenanceAction(ArgString(message, "action")); break;
                    case "maintOpen":
                        var gameDirectory = GameDirectory();
                        if (String.IsNullOrEmpty(gameDirectory)) Toast("请先在启动页选择游戏实例。");
                        else Process.Start("explorer.exe", gameDirectory);
                        break;
                    case "showLan": ShowLan(); break;
                    case "setLang": Localization.SetEnglish(ArgBool(message, "en")); break;
                    case "cancelOp": CancelCurrentOperation(); break;
                }
            }
            catch (Exception error)
            {
                Toast(error.Message);
            }
            if (!IsDisposed) PushState(false);
        }

        private static List<string> ComboItems(ComboBox box)
        {
            var items = new List<string>();
            foreach (var item in box.Items) items.Add(Convert.ToString(item));
            return items;
        }

        private static string ComboValue(ComboBox box)
        {
            return box.SelectedItem == null ? "" : Convert.ToString(box.SelectedItem);
        }

        private Dictionary<string, object> BuildState()
        {
            int totalMb, availableMb;
            MemoryPlanner.TryRead(out totalMb, out availableMb);
            var profileRows = new List<object>();
            foreach (var profile in profiles)
                profileRows.Add(new Dictionary<string, object>
                {
                    { "name", profile.name ?? profile.version },
                    { "version", profile.version },
                    { "source", Localization.T(profile.source ?? "本地扫描") },
                    { "path", String.IsNullOrEmpty(profile.gameDir) ? profile.root : profile.gameDir }
                });
            var versionItems = new List<string>();
            foreach (var item in versionBox.Items) versionItems.Add(Convert.ToString(item));
            var packageRows = new List<object>();
            foreach (ListViewItem row in packageList.Items)
            {
                var info = row.Tag as GamePackageInfo;
                packageRows.Add(new Dictionary<string, object>
                {
                    { "file", row.SubItems[0].Text },
                    { "versions", row.SubItems.Count > 1 ? row.SubItems[1].Text : "" },
                    { "status", row.SubItems.Count > 2 ? row.SubItems[2].Text : "" },
                    { "size", row.SubItems.Count > 3 ? row.SubItems[3].Text : "" },
                    { "valid", info != null && info.IsValid }
                });
            }
            var officialRows = new List<object>();
            string officialSelected = "";
            foreach (ListViewItem row in officialList.Items)
            {
                var official = row.Tag as OfficialVersion;
                if (row.Selected && official != null) officialSelected = official.id;
                officialRows.Add(new Dictionary<string, object>
                {
                    { "id", official == null ? row.SubItems[0].Text : official.id },
                    { "type", row.SubItems.Count > 1 ? row.SubItems[1].Text : "" },
                    { "time", row.SubItems.Count > 2 ? row.SubItems[2].Text : "" },
                    { "local", row.SubItems.Count > 3 ? row.SubItems[3].Text : "" }
                });
            }
            var content = new List<object>();
            foreach (var page in pages)
            {
                var files = new List<object>();
                if (page.List != null)
                    foreach (ListViewItem row in page.List.Items)
                        files.Add(new Dictionary<string, object>
                        {
                            { "name", row.SubItems[0].Text },
                            { "info", row.SubItems.Count > 1 ? row.SubItems[1].Text : "" },
                            { "size", row.SubItems.Count > 2 ? row.SubItems[2].Text : "" }
                        });
                content.Add(new Dictionary<string, object>
                {
                    { "instance", page.InstanceLabel == null ? "" : page.InstanceLabel.Text },
                    { "location", page.Location == null ? "" : page.Location.Text },
                    { "files", files }
                });
            }
            return new Dictionary<string, object>
            {
                { "lang", Localization.IsEnglish ? "en" : "zh" },
                { "name", Player }, { "signedIn", account.game!=null }, { "signingIn", signingIn },
                { "profiles", profileRows },
                { "selIdx", selectedProfile == null ? -1 : profiles.IndexOf(selectedProfile) },
                { "root", GameRoot },
                { "versions", versionItems },
                { "version", SelectedVersion },
                { "memCustom", customMemory.Checked },
                { "memMb", (int)memoryMbBox.Value },
                { "memMax", (int)memoryMbBox.Maximum },
                { "memTotal", totalMb },
                { "memAvail", availableMb },
                { "memAlloc", SelectedMemoryMb() },
                { "customRes", customResolution.Checked },
                { "width", (int)widthBox.Value },
                { "height", (int)heightBox.Value },
                { "java", javaLabel.Text },
                { "packages", packageRows },
                { "pkgSel", packageList.SelectedItems.Count == 0 ? -1 : packageList.SelectedIndices[0] },
                { "pkgVersions", ComboItems(packageVersionBox) },
                { "pkgVersion", ComboValue(packageVersionBox) },
                { "instName", instanceNameBox.Text },
                { "instLoc", instanceLocationBox.Text },
                { "loaderIdx", loaderBox.SelectedIndex },
                { "loaderEnabled", loaderBox.Enabled },
                { "loaderVersions", ComboItems(loaderVersionBox) },
                { "loaderVersion", ComboValue(loaderVersionBox) },
                { "fabricEnabled", fabricApiCheck.Enabled },
                { "fabricChecked", fabricApiCheck.Checked },
                { "fabricVersions", ComboItems(fabricApiVersionBox) },
                { "fabricVersion", ComboValue(fabricApiVersionBox) },
                { "createEnabled", createInstanceButton.Enabled },
                { "pkgStatus", packageStatus.Text },
                { "official", new Dictionary<string, object>
                    {
                        { "mode", officialMode },
                        { "loading", officialListLoading },
                        { "rows", officialRows },
                        { "selId", officialSelected },
                        { "status", officialStatus.Text },
                        { "dlEnabled", officialDownloadButton.Enabled },
                        { "typeIdx", officialType.SelectedIndex }
                    } },
                { "content", content },
                { "maint", new Dictionary<string, object>
                    {
                        { "instance", maintenanceInstance == null ? "" : maintenanceInstance.Text },
                        { "result", maintenanceResult == null ? "" : maintenanceResult.Text }
                    } },
                { "busy", installingGamePackage },
                { "importStatus", importStatus.Text }
            };
        }

        private void PushState(bool force)
        {
            if (!webReady || web == null || web.CoreWebView2 == null || IsDisposed) return;
            try
            {
                var state = json.Serialize(BuildState());
                if (!force && state == lastPushedState) return;
                lastPushedState = state;
                var ignored = web.CoreWebView2.ExecuteScriptAsync("window.__zstate&&window.__zstate(" + state + ");");
            }
            catch { /* A transient serialization issue must not break the shell. */ }
        }

        private void Toast(string message)
        {
            if (!webReady || web == null || web.CoreWebView2 == null || IsDisposed) return;
            try
            {
                var ignored = web.CoreWebView2.ExecuteScriptAsync("window.__ztoast&&window.__ztoast(" +
                    json.Serialize(message ?? "") + ");");
            }
            catch { }
        }
    }
}