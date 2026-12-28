using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using MessageBox = QidongqiPortable.LocalizedMessageBox;

[assembly: System.Reflection.AssemblyVersion("1.7.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.7.0.0")]
namespace QidongqiPortable
{
    internal sealed class Settings
    {
        public string root { get; set; }
        public string version { get; set; }
        public string username { get; set; }
        public int memory { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public bool customResolution { get; set; }
        public string memoryMode { get; set; }
        public int memoryMb { get; set; }
        public string gameDir { get; set; }
        public string instancesDir { get; set; }
    }

    internal sealed class GameProfile
    {
        public string name { get; set; }
        public string root { get; set; }
        public string version { get; set; }
        public string gameDir { get; set; }
        public string source { get; set; }
        // Null means that this instance inherits the corresponding global setting.
        public string memoryMode { get; set; }
        public int? memoryMb { get; set; }
        public bool? customResolution { get; set; }
        public int? width { get; set; }
        public int? height { get; set; }
    }

    internal sealed class LoaderVersionResult
    {
        public List<string> loader_versions { get; set; }
        public List<string> fabric_api_versions { get; set; }
    }

    internal sealed class LoaderInstallChoice
    {
        public string Loader = "";
        public string Version = "";
        public string FabricApiVersion = "";
    }

    // The download hand-off has its own modal step; the library's manual creation flow is unchanged.
    internal sealed class LoaderSelectionForm : Form
    {
        private readonly Func<string, Task<LoaderVersionResult>> fetchVersions;
        private readonly ComboBox loader = new ComboBox();
        private readonly ComboBox version = new ComboBox();
        private readonly ComboBox fabricApiVersion = new ComboBox();
        private readonly CheckBox fabricApi = new CheckBox();
        private readonly Label status = new Label();
        private readonly Button next = new RoundedButton();
        private int requestToken;
        public LoaderInstallChoice Choice { get; private set; }

        public LoaderSelectionForm(string gameVersion, Func<string, Task<LoaderVersionResult>> fetchVersions)
        {
            this.fetchVersions = fetchVersions;
            Text = "选择模组加载器";
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.White;
            ForeColor = Color.FromArgb(35, 53, 74);
            ClientSize = new Size(520, 290);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Controls.Add(new Label { Text = "游戏 " + gameVersion + " 已下载，选择要加入的模组加载器", Location = new Point(24, 18), Size = new Size(470, 28), Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold) });
            Controls.Add(new Label { Text = "不需要加载器可保留“原版”。加载器版本会从官方源读取。", Location = new Point(24, 49), Size = new Size(470, 23), ForeColor = Color.DimGray });
            Controls.Add(new Label { Text = "加载器", Location = new Point(24, 88), Size = new Size(102, 25) });
            loader.Location = new Point(130, 85);
            loader.Size = new Size(360, 26);
            loader.DropDownStyle = ComboBoxStyle.DropDownList;
            loader.Items.AddRange(new object[] { "不安装（原版）", "Fabric", "Forge", "NeoForge" });
            Controls.Add(loader);
            Controls.Add(new Label { Text = "加载器版本", Location = new Point(24, 126), Size = new Size(102, 25) });
            version.Location = new Point(130, 123);
            version.Size = new Size(360, 26);
            version.DropDownStyle = ComboBoxStyle.DropDownList;
            Controls.Add(version);
            fabricApi.Text = "同时安装 Fabric API";
            fabricApi.Location = new Point(24, 163);
            fabricApi.Size = new Size(190, 26);
            fabricApi.Checked = true;
            Controls.Add(fabricApi);
            fabricApiVersion.Location = new Point(215, 162);
            fabricApiVersion.Size = new Size(275, 26);
            fabricApiVersion.DropDownStyle = ComboBoxStyle.DropDownList;
            Controls.Add(fabricApiVersion);
            status.Location = new Point(24, 199);
            status.Size = new Size(470, 26);
            status.ForeColor = Color.FromArgb(19, 105, 199);
            Controls.Add(status);
            next.Text = "下一步：选择保存位置";
            next.Location = new Point(301, 238);
            next.Size = new Size(189, 36);
            next.BackColor = Color.FromArgb(19, 105, 199);
            next.ForeColor = Color.White;
            next.Cursor = Cursors.Hand;
            next.Click += delegate
            {
                var kind = SelectedLoader;
                if (kind.Length != 0 && version.SelectedItem == null) return;
                Choice = new LoaderInstallChoice { Loader = kind,
                    Version = kind.Length == 0 ? "" : version.SelectedItem.ToString(),
                    FabricApiVersion = kind == "fabric" && fabricApi.Checked && fabricApiVersion.SelectedItem != null
                        ? fabricApiVersion.SelectedItem.ToString() : "" };
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(next);
            var cancel = new RoundedButton { Text = "暂时不了", Location = new Point(189, 238), Size = new Size(104, 36), BackColor = Color.White, Cursor = Cursors.Hand };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);
            CancelButton = cancel;
            AcceptButton = next;
            loader.SelectedIndexChanged += async delegate { await RefreshVersions(); };
            fabricApi.CheckedChanged += delegate { fabricApiVersion.Enabled = fabricApi.Enabled && fabricApi.Checked; };
            loader.SelectedIndex = 0;
        }

        private string SelectedLoader
        {
            get { return loader.SelectedIndex == 1 ? "fabric" : loader.SelectedIndex == 2 ? "forge" :
                loader.SelectedIndex == 3 ? "neoforge" : ""; }
        }

        private async Task RefreshVersions()
        {
            int request = ++requestToken;
            version.Items.Clear();
            fabricApiVersion.Items.Clear();
            string kind = SelectedLoader;
            version.Enabled = kind.Length != 0;
            fabricApi.Enabled = kind == "fabric";
            fabricApiVersion.Enabled = kind == "fabric" && fabricApi.Checked;
            next.Enabled = kind.Length == 0;
            if (kind.Length == 0) { status.Text = "将创建原版游戏实例。"; return; }
            status.Text = "正在读取 " + loader.SelectedItem + " 的可用版本……";
            try
            {
                var result = await fetchVersions(kind);
                if (IsDisposed || request != requestToken) return;
                if (result == null || result.loader_versions == null || result.loader_versions.Count == 0)
                { status.Text = "此游戏版本暂无可安装的 " + loader.SelectedItem + "。可换一种加载器。"; return; }
                foreach (var item in result.loader_versions) version.Items.Add(item);
                version.SelectedIndex = 0;
                if (kind == "fabric" && result.fabric_api_versions != null)
                    foreach (var item in result.fabric_api_versions) fabricApiVersion.Items.Add(item);
                if (fabricApiVersion.Items.Count > 0) fabricApiVersion.SelectedIndex = 0;
                else if (kind == "fabric") { fabricApi.Checked = false; fabricApi.Enabled = false; }
                status.Text = "已找到 " + version.Items.Count + " 个加载器版本。";
                next.Enabled = true;
            }
            catch (Exception error)
            {
                if (IsDisposed || request != requestToken) return;
                status.Text = "读取失败：" + error.Message;
                next.Enabled = false;
            }
        }
    }

    internal sealed class LoaderInstallResult
    {
        public string version { get; set; }
    }

    internal sealed class OfficialVersion
    {
        public string id { get; set; }
        public string type { get; set; }
        public string releaseTime { get; set; }
    }

    internal sealed class OfficialVersionList
    {
        public List<OfficialVersion> versions { get; set; }
    }

    internal sealed class OfficialDownloadResult
    {
        public string path { get; set; }
        public string version { get; set; }
    }

    internal sealed class ContentPage
    {
        public string Folder;
        public string Filter;
        public string[] Extensions;
        public ListView List;
        public TextBox Search;
        public System.Windows.Forms.Timer SearchTimer;
        public Label Location;
        public Label InstanceLabel;
        public Label EmptyState;
        public Label AnalysisLabel;
    }

    internal sealed class ModInfoCacheEntry
    {
        public long Length;
        public long ModifiedTicks;
        public string Description;
    }

    internal sealed class GradientPanel : Panel
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var brush = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(15, 91, 180), Color.FromArgb(39, 137, 216), LinearGradientMode.Horizontal))
                e.Graphics.FillRectangle(brush, ClientRectangle);
        }
    }

    internal sealed class AvatarBadge : Control
    {
        private readonly Font letterFont = new Font("Microsoft YaHei UI", 23F, FontStyle.Bold);

        public AvatarBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(64, 64);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var circle = new Rectangle(2, 2, Width - 5, Height - 5);
            using (var fill = new LinearGradientBrush(circle, Color.FromArgb(21, 112, 206),
                Color.FromArgb(73, 164, 232), LinearGradientMode.ForwardDiagonal))
                e.Graphics.FillEllipse(fill, circle);
            TextRenderer.DrawText(e.Graphics, "Z", letterFont,
                circle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) letterFont.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class RoundedButton : Button
    {
        public bool ShowCloseIcon { get; set; }
        private static readonly System.Windows.Forms.Timer animationClock = new System.Windows.Forms.Timer { Interval = 16 };
        private static readonly HashSet<RoundedButton> activeAnimations = new HashSet<RoundedButton>();
        private float hoverProgress;
        private float pressProgress;
        private float rippleProgress = 1F;
        private Point rippleOrigin;
        private bool hovered;
        private bool pressed;

        static RoundedButton()
        {
            animationClock.Tick += delegate
            {
                foreach (var button in activeAnimations.ToArray())
                {
                    if (button.IsDisposed || button.Disposing) { activeAnimations.Remove(button); continue; }
                    button.AdvanceAnimation();
                }
                if (activeAnimations.Count == 0) animationClock.Stop();
            };
        }

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
        }

        private void RequestAnimation()
        {
            if (IsDisposed || Disposing) return;
            activeAnimations.Add(this);
            if (!animationClock.Enabled) animationClock.Start();
        }

        private void AdvanceAnimation()
        {
            float hoverTarget = hovered && Enabled ? 1F : 0F;
            float pressTarget = pressed && Enabled ? 1F : 0F;
            float oldHover = hoverProgress, oldPress = pressProgress, oldRipple = rippleProgress;
            hoverProgress = Approach(hoverProgress, hoverTarget, 0.32F);
            pressProgress = Approach(pressProgress, pressTarget, 0.46F);
            if (rippleProgress < 1F) rippleProgress = Math.Min(1F, rippleProgress + 0.12F);
            if (oldHover != hoverProgress || oldPress != pressProgress || oldRipple != rippleProgress)
                Invalidate();
            if (hoverProgress == hoverTarget && pressProgress == pressTarget && rippleProgress >= 1F)
                activeAnimations.Remove(this);
        }

        private static float Approach(float current, float target, float speed)
        {
            if (Math.Abs(current - target) < 0.02F) return target;
            return current + (target - current) * speed;
        }

        private static Color Mix(Color first, Color second, float amount)
        {
            amount = Math.Max(0F, Math.Min(1F, amount));
            return Color.FromArgb((int)(first.R + (second.R - first.R) * amount),
                (int)(first.G + (second.G - first.G) * amount),
                (int)(first.B + (second.B - first.B) * amount));
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            // Clip the actual window shape. A button may sit on a painted white card while
            // its parent TabPage is blue; painting the parent's BackColor leaves square corners.
            if (Width < 3 || Height < 3) return;
            using (var shape = MainForm.RoundPath(new Rectangle(0, 0, Width, Height), 10))
            {
                var previous = Region;
                Region = new Region(shape);
                if (previous != null) previous.Dispose();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            RequestAnimation();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            pressed = false;
            RequestAnimation();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                pressed = true;
                rippleOrigin = e.Location;
                rippleProgress = 0F;
                RequestAnimation();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            RequestAnimation();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            pressed = false;
            RequestAnimation();
            base.OnEnabledChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) activeAnimations.Remove(this);
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : SystemColors.Control);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(1, 1, Width - 3, Height - 3);
            bool light = BackColor.GetBrightness() > 0.78F;
            Color fill = Enabled ? BackColor : Color.FromArgb(242, 245, 248);
            fill = Mix(fill, light ? Color.FromArgb(225, 240, 255) : Color.White,
                hoverProgress * (light ? 0.68F : 0.12F));
            fill = Mix(fill, light ? Color.FromArgb(190, 221, 250) : Color.Black,
                pressProgress * (light ? 0.52F : 0.14F));
            using (var path = MainForm.RoundPath(rect, 10))
            using (var background = new SolidBrush(fill))
            {
                e.Graphics.FillPath(background, path);
                if (FlatAppearance.BorderSize > 0)
                    using (var border = new Pen(Mix(FlatAppearance.BorderColor,
                        Color.FromArgb(43, 139, 224), hoverProgress * 0.75F), FlatAppearance.BorderSize))
                        e.Graphics.DrawPath(border, path);
                if (rippleProgress < 1F && Enabled)
                {
                    var state = e.Graphics.Save();
                    e.Graphics.SetClip(path);
                    float radius = (float)Math.Sqrt(Width * Width + Height * Height) * rippleProgress;
                    using (var ripple = new SolidBrush(Color.FromArgb((int)(42 * (1F - rippleProgress)),
                        light ? Color.FromArgb(42, 130, 214) : Color.White)))
                        e.Graphics.FillEllipse(ripple, rippleOrigin.X - radius, rippleOrigin.Y - radius,
                            radius * 2F, radius * 2F);
                    e.Graphics.Restore(state);
                }
            }
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left :
                 TextAlign == ContentAlignment.MiddleRight ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter);
            var textRect = new Rectangle(rect.X + 10, rect.Y + (pressProgress > 0.5F ? 1 : 0),
                Math.Max(0, rect.Width - 20), rect.Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textRect,
                Enabled ? ForeColor : Color.FromArgb(150, 160, 170), flags);
            if (ShowCloseIcon)
            {
                using (var pen = new Pen(Enabled ? ForeColor : Color.FromArgb(150, 160, 170), 2.2F))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    float x = Width / 2F, y = Height / 2F + (pressProgress > 0.5F ? 1F : 0F);
                    e.Graphics.DrawLine(pen, x - 5F, y - 5F, x + 5F, y + 5F);
                    e.Graphics.DrawLine(pen, x + 5F, y - 5F, x - 5F, y + 5F);
                }
            }
            if (Focused && ShowFocusCues)
                using (var focusPath = MainForm.RoundPath(Rectangle.Inflate(rect, -4, -4), 7))
                using (var focusPen = new Pen(Color.FromArgb(62, 145, 223)))
                    e.Graphics.DrawPath(focusPen, focusPath);
        }
    }

    internal sealed partial class MainForm : Form
    {
        private readonly string home = AppDomain.CurrentDomain.BaseDirectory;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly TextBox rootBox = new TextBox();
        private readonly ComboBox versionBox = new ComboBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly Label nameErrorLabel = new Label();
        private readonly Button gamePicker = new RoundedButton();
        private readonly Button gamePickerArrow = new RoundedButton();
        private readonly Panel gamePickerList = new Panel();
        private readonly RadioButton automaticMemory = new RadioButton();
        private readonly RadioButton customMemory = new RadioButton();
        private readonly TrackBar memorySlider = new TrackBar();
        private readonly NumericUpDown memoryMbBox = new NumericUpDown();
        private readonly Label memoryUsedValue = new Label();
        private readonly Label memoryGameValue = new Label();
        private readonly MemoryUsageBar memoryBar = new MemoryUsageBar();
        private readonly System.Windows.Forms.Timer memoryTimer = new System.Windows.Forms.Timer();
        private readonly NumericUpDown widthBox = new NumericUpDown();
        private readonly NumericUpDown heightBox = new NumericUpDown();
        private readonly CheckBox customResolution = new CheckBox();
        private readonly Label javaLabel = new Label();
        private readonly Label gamePickerHint = new Label();
        private readonly Button instanceSettingsButton = new RoundedButton();
        private readonly List<ContentPage> pages = new List<ContentPage>();
        private readonly Dictionary<string, ModInfoCacheEntry> modInfoCache =
            new Dictionary<string, ModInfoCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<LaunchMonitorForm> activeLaunches = new List<LaunchMonitorForm>();
        private readonly Font navigationRegular = new Font("Microsoft YaHei UI", 9F);
        private readonly Font navigationBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        private readonly List<GameProfile> profiles = new List<GameProfile>();
        private readonly HashSet<string> hiddenProfileKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ListView profileList = new ListView();
        private readonly TextBox profileSearch = new TextBox();
        private readonly Label importStatus = new Label();
        private readonly Button importPackButton = new RoundedButton();
        private readonly ListView packageList = new ListView();
        private readonly ListView officialList = new ListView();
        private readonly TextBox officialSearch = new TextBox();
        private readonly ComboBox officialType = new ComboBox();
        private readonly Label officialStatus = new Label();
        private readonly Button officialDownloadButton = new RoundedButton();
        private readonly Button officialLoadButton = new RoundedButton();
        private readonly Button officialEmptyLoadButton = new RoundedButton();
        private readonly Panel officialPanel = new Panel();
        private readonly ProgressBar officialProgress = new ProgressBar();
        private readonly List<OfficialVersion> officialVersions = new List<OfficialVersion>();
        private readonly HashSet<string> localVersionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Button localOpenButton;
        private Button localRefreshButton;
        private Button localTabButton;
        private Button officialTabButton;
        private Label libraryTitle;
        private Label libraryHint;
        private readonly Label packageEmptyState = new Label();
        private readonly ComboBox packageVersionBox = new ComboBox();
        private readonly ComboBox loaderBox = new ComboBox();
        private readonly ComboBox loaderVersionBox = new ComboBox();
        private readonly CheckBox fabricApiCheck = new CheckBox();
        private readonly ComboBox fabricApiVersionBox = new ComboBox();
        private readonly TextBox instanceNameBox = new TextBox();
        private readonly TextBox instanceLocationBox = new TextBox();
        private readonly Label packageStatus = new Label();
        private readonly Button createInstanceButton = new RoundedButton();
        private readonly TabControl tabs = new TabControl();
        private readonly List<Button> navigation = new List<Button>();
        private static readonly Color Accent = Color.FromArgb(19, 105, 199);
        private static readonly Color Canvas = Color.FromArgb(238, 246, 253);
        private static readonly Color Ink = Color.FromArgb(35, 53, 74);
        private Settings saved = new Settings();
        private bool initializing = true;
        private bool loadingProfile;
        private bool installingGamePackage;
        private volatile Process activeInstallerProcess;
        private volatile bool operationCancelled;
        private CancellationTokenSource operationToken;
        private Button cancelOperationButton;
        private Button headerSettingsButton;
        private int loaderRequestToken;
        private int packageScanToken;
        private bool officialMode;
        private bool officialListLoading;
        private string cachedModPath;
        private DateTime cachedModStamp;
        private int cachedModCount;
        private string activeGameDir;
        private GameProfile selectedProfile;

        public MainForm()
        {
            Text = "Z启动器 · 离线版 1.7.0";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(1110, 700);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Canvas;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            var header = new Panel { Location = new Point(0, 0), Size = new Size(1110, 64), BackColor = Accent };
            var brand = new Label { Text = "Z启动器", Location = new Point(24, 5), Size = new Size(210, 34),
                ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold) };
            header.Controls.Add(brand);
            var subtitle = new Label { Text = "轻量 · 本地实例 · 独立配置", Location = new Point(26, 40),
                Size = new Size(320, 19), Font = new Font("Microsoft YaHei UI", 8F),
                ForeColor = Color.FromArgb(225, 240, 255) };
            header.Controls.Add(subtitle);
            var headerLaunch = new RoundedButton { Text = "▶  启动", Location = new Point(395, 12), Size = new Size(108, 40),
                FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Accent, Cursor = Cursors.Hand,
                Font = navigationBold };
            headerLaunch.FlatAppearance.BorderSize = 0;
            headerLaunch.Click += delegate { tabs.SelectedIndex = 0; };
            header.Controls.Add(headerLaunch);
            var headerLibrary = new RoundedButton { Text = "▦  游戏资源库", Location = new Point(507, 12), Size = new Size(128, 40),
                FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Cursor = Cursors.Hand };
            headerLibrary.FlatAppearance.BorderSize = 0;
            headerLibrary.Click += delegate { tabs.SelectedIndex = 1; };
            header.Controls.Add(headerLibrary);
            var headerManage = new RoundedButton { Text = "◇  资源管理", Location = new Point(639, 12), Size = new Size(126, 40),
                FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Cursor = Cursors.Hand };
            headerManage.FlatAppearance.BorderSize = 0;
            headerManage.Click += delegate { tabs.SelectedIndex = 2; };
            header.Controls.Add(headerManage);
            var lanButton = Button("局域网联机", 769, 12, 137);
            lanButton.Height = 40;
            lanButton.Click += delegate { ShowLan(); };
            header.Controls.Add(lanButton);
            FormClosed += delegate { StopLan(); };
            headerSettingsButton = new RoundedButton { Text = "⚙  设置", Location = new Point(912, 12), Size = new Size(98, 40),
                FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Cursor = Cursors.Hand };
            headerSettingsButton.FlatAppearance.BorderSize = 0;
            headerSettingsButton.Click += delegate { tabs.SelectedIndex = tabs.TabPages.Count - 1; };
            header.Controls.Add(headerSettingsButton);
            var offline = new Label { Text = "● 离线", Location = new Point(1013, 18), Size = new Size(82, 29),
                ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(14, 91, 175) };
            header.Controls.Add(offline);
            cancelOperationButton = new RoundedButton { Text = "取消安装", Location = new Point(918, 16),
                Size = new Size(88, 32), BackColor = Color.White, ForeColor = Accent,
                Cursor = Cursors.Hand, Visible = false };
            cancelOperationButton.Click += delegate { CancelCurrentOperation(); };
            header.Controls.Add(cancelOperationButton);
            var body = new Panel { Location = new Point(0, 64), Size = new Size(1110, 636), BackColor = Canvas };
            Controls.Add(body);
            Controls.Add(header);
            var side = new Panel { Location = new Point(0, 0), Size = new Size(176, 636),
                BackColor = Color.FromArgb(250, 252, 255) };
            var workspace = new Panel { Location = new Point(176, 0), Size = new Size(934, 636),
                BackColor = Canvas };
            body.Controls.Add(side);
            body.Controls.Add(workspace);

            tabs.Dock = DockStyle.Fill;
            tabs.Appearance = TabAppearance.FlatButtons;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(0, 1);
            workspace.Controls.Add(tabs);

            var launchPage = new TabPage("启动游戏");
            launchPage.BackColor = Canvas;
            tabs.TabPages.Add(launchPage);
            BuildLaunchPage(launchPage);
            AddGameLibraryPage(tabs);
            AddContentPage(tabs, "模组", "mods", "模组 JAR", new[] { ".jar", ".jar.disabled" }, "*.jar;*.jar.disabled");
            AddContentPage(tabs, "光影包", "shaderpacks", "光影包", new[] { ".zip" }, "*.zip");
            AddContentPage(tabs, "材质包", "resourcepacks", "材质包", new[] { ".zip" }, "*.zip");
            BuildMaintenancePage(tabs);
            BuildSettingsPage(tabs);

            var sideTitle = new Label { Text = "开始", Location = new Point(22, 26), Size = new Size(130, 25),
                ForeColor = Color.FromArgb(115, 138, 163), Font = new Font(Font, FontStyle.Bold) };
            side.Controls.Add(sideTitle);
            var manageTitle = new Label { Text = "资源管理", Location = new Point(22, 203), Size = new Size(130, 25),
                ForeColor = Color.FromArgb(115, 138, 163), Font = new Font(Font, FontStyle.Bold) };
            side.Controls.Add(manageTitle);
            string[] navNames = { "▶   启动游戏", "◫   游戏资源库", "◇   模组管理", "✦   光影包", "▣   材质包", "▤   实例维护" };
            int[] navY = { 60, 116, 237, 293, 349, 405 };
            for (int i = 0; i < navNames.Length; i++)
            {
                int index = i;
                var nav = new RoundedButton { Text = navNames[i], Location = new Point(11, navY[i]),
                    Size = new Size(154, 43), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                    Font = navigationRegular, Cursor = Cursors.Hand };
                nav.FlatAppearance.BorderSize = 0;
                nav.Click += delegate { tabs.SelectedIndex = index; };
                navigation.Add(nav);
                side.Controls.Add(nav);
            }
            var sideNote = new Label { Text = "本地启动 · 离线身份\n联网仅用于安装", Location = new Point(22, 545),
                Size = new Size(145, 60), ForeColor = Color.FromArgb(129, 150, 173),
                Font = new Font("Microsoft YaHei UI", 8F) };
            side.Controls.Add(sideNote);
            var sideCredit = new LinkLabel { Text = "布局参考 PCL · 龙腾猫跃\n第三方独立实现", Location = new Point(21, 586),
                Size = new Size(150, 43), Font = new Font("Microsoft YaHei UI", 7.5F),
                LinkColor = Color.FromArgb(76, 116, 157), ActiveLinkColor = Accent, BackColor = side.BackColor };
            sideCredit.LinkClicked += delegate { OpenPclProject(); };
            side.Controls.Add(sideCredit);
            ApplyTheme();
            UpdateNavigation();

            tabs.SelectedIndexChanged += delegate { UpdateNavigation(); RefreshAllContent(); RefreshMaintenance(); };
            Action updateHeader = delegate
            {
                Button[] headerTabs = { headerLaunch, headerLibrary, headerManage, headerSettingsButton };
                int selected = tabs.SelectedIndex == 0 ? 0 : tabs.SelectedIndex == 1 ? 1 :
                    tabs.SelectedIndex == tabs.TabPages.Count - 1 ? 3 : 2;
                for (int i = 0; i < headerTabs.Length; i++)
                {
                    headerTabs[i].BackColor = i == selected ? Color.White : Accent;
                    headerTabs[i].ForeColor = i == selected ? Accent : Color.White;
                    headerTabs[i].Font = i == selected ? navigationBold : navigationRegular;
                    headerTabs[i].Invalidate();
                }
            };
            tabs.SelectedIndexChanged += delegate { updateHeader(); };
            updateHeader();
            Action updatePageLayout = delegate
            {
                bool launch = tabs.SelectedIndex == 0;
                side.Visible = !launch;
                workspace.Location = launch ? new Point(0, 0) : new Point(176, 0);
                workspace.Size = launch ? new Size(1110, 636) : new Size(934, 636);
            };
            tabs.SelectedIndexChanged += delegate { updatePageLayout(); };
            updatePageLayout();
            Shown += delegate { updatePageLayout(); updateHeader(); };
            rootBox.TextChanged += delegate { if (!loadingProfile) { activeGameDir = null; selectedProfile = null; UpdateGamePickerText(); } RefreshAllContent(); };
            versionBox.SelectedIndexChanged += delegate { if (!loadingProfile) { activeGameDir = null; selectedProfile = null; UpdateGamePickerText(); } UpdateJavaLabel(); RefreshAllContent(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (installingGamePackage)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, "安装或导入仍在进行。可以点击顶部“取消安装”，等待清理完成后再关闭。", "操作进行中");
                    return;
                }
                if(worldBusy || bgRunning) {
                    e.Cancel=true;
                    Toast("请等待存档操作结束或在下载中心取消下载 / Finish saving or cancel the background download first");
                    return;
                }
                if (activeLaunches.Count > 0 && MessageBox.Show(this,
                    "游戏仍在运行。关闭启动器后，将无法在游戏崩溃时弹出导出日志提示。仍要关闭吗？",
                    "游戏运行中", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                { e.Cancel = true; return; }
                SaveSettings(); SaveProfiles();
            };
            LoadSettings();
            LoadHiddenProfiles();
            LoadProfiles();
            RecoverManagedProfiles();
            Shown += async delegate { await RefreshGamePackages(); };
            memoryTimer.Interval = 5000;
            memoryTimer.Tick += delegate { UpdateMemoryDisplay(); };
            memoryTimer.Start();
            FormClosed += delegate { memoryTimer.Stop(); memoryTimer.Dispose(); };
            initializing = false;
            ScanVersions();
            if (!String.IsNullOrEmpty(saved.gameDir) && Directory.Exists(saved.gameDir))
            { activeGameDir = saved.gameDir; RefreshAllContent(); }
            var remembered = profiles.Find(p => String.Equals(p.root, GameRoot, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(p.version, SelectedVersion, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(p.gameDir ?? "", saved.gameDir ?? "", StringComparison.OrdinalIgnoreCase));
            if (remembered != null) SelectProfile(remembered);
            else UpdateGamePickerText();
            Action onLanguageChanged = delegate
            {
                if (IsDisposed) return;
                RefreshOfficialRows();
                RefreshProfiles();
                foreach (ListViewItem row in packageList.Items)
                {
                    var info = row.Tag as GamePackageInfo;
                    if (info != null && row.SubItems.Count > 2)
                        row.SubItems[2].Text = Localization.T(info.IsValid ? "可创建实例" : "结构有误");
                }
                RefreshAllContent();
            };
            Localization.LanguageChanged += onLanguageChanged;
            FormClosed += delegate { Localization.LanguageChanged -= onLanguageChanged; };
            InitializeWebUi();
        }

        private void BeginOperation(bool showHeaderCancel = true)
        {
            operationCancelled = false;
            if (operationToken != null) operationToken.Dispose();
            operationToken = new CancellationTokenSource();
            installingGamePackage = true;
            headerSettingsButton.Visible = !showHeaderCancel;
            cancelOperationButton.Visible = showHeaderCancel;
            cancelOperationButton.Enabled = true;
            cancelOperationButton.Text = "取消安装";
        }

        private void EndOperation()
        {
            activeInstallerProcess = null;
            installingGamePackage = false;
            headerSettingsButton.Visible = true;
            cancelOperationButton.Visible = false;
            if (operationToken != null) { operationToken.Dispose(); operationToken = null; }
        }

        private void CancelCurrentOperation()
        {
            if (!installingGamePackage) return;
            operationCancelled = true;
            if (operationToken != null) operationToken.Cancel();
            cancelOperationButton.Enabled = false;
            cancelOperationButton.Text = "正在取消…";
            var process = activeInstallerProcess;
            if (process != null)
            {
                try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }

        private void CheckOperationCancelled()
        {
            if (operationCancelled) throw new OperationCanceledException("操作已取消；未完成的下载缓存会在下次重试时继续使用。");
        }

        private static Label Label(string value, int x, int y, int width)
        {
            return new Label { Text = value, Location = new Point(x, y), Size = new Size(width, 25) };
        }

        private void OpenPclProject()
        {
            try { Process.Start("https://github.com/Meloong-Git/PCL"); }
            catch (Exception error) { MessageBox.Show(this, "无法打开 PCL 项目页面：" + error.Message, "来源说明"); }
        }

        private static Button Button(string value, int x, int y, int width)
        {
            var button = new RoundedButton { Text = value, Location = new Point(x, y), Size = new Size(width, 34),
                FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Ink, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            return button;
        }

        private void UpdateNavigation()
        {
            for (int i = 0; i < navigation.Count; i++)
            {
                bool selected = i == tabs.SelectedIndex;
                navigation[i].BackColor = selected ? Color.FromArgb(224, 240, 255) : Color.FromArgb(250, 252, 255);
                navigation[i].ForeColor = selected ? Accent : Ink;
                navigation[i].Font = selected ? navigationBold : navigationRegular;
            }
        }

        internal static GraphicsPath RoundPath(Rectangle rect, int radius)
        {
            int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            var path = new GraphicsPath();
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void PaintCard(Graphics graphics, Rectangle rect)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundPath(rect, 10))
            using (var background = new SolidBrush(Color.White))
            using (var border = new Pen(Color.FromArgb(210, 225, 239)))
            {
                graphics.FillPath(background, path);
                graphics.DrawPath(border, path);
            }
        }

        private static void AddCard(TabPage page, int x, int y, int width, int height)
        {
            var rect = new Rectangle(x, y, width, height);
            page.Paint += delegate(object sender, PaintEventArgs e) { PaintCard(e.Graphics, rect); };
        }

        private void ApplyTheme()
        {
            foreach (TabPage page in tabs.TabPages)
            {
                page.BackColor = Canvas;
                foreach (Control control in page.Controls)
                {
                    if (control is TextBox) ((TextBox)control).BorderStyle = BorderStyle.FixedSingle;
                    if (control is Label || control is CheckBox) control.BackColor = Color.White;
                    if (control is ListView)
                    {
                        ((ListView)control).BackColor = Color.White;
                        ((ListView)control).BorderStyle = BorderStyle.None;
                        ((ListView)control).GridLines = false;
                    }
                    if (control is Label && control.ForeColor == Color.Black) control.ForeColor = Ink;
                }
            }
        }

        private static void StylePrimary(Button button)
        {
            button.BackColor = Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
        }

        private void BuildLaunchPage(TabPage tab)
        {
            // The launch view deliberately has a profile rail and a work area;
            // other pages keep the management sidebar. No PCL UI assets are used.
            var identityRail = new Panel { Location = new Point(0, 0), Size = new Size(365, 636), BackColor = Color.White };
            tab.Controls.Add(identityRail);
            identityRail.SendToBack();
            tab.Paint += delegate(object sender, PaintEventArgs e)
            {
                foreach (Rectangle rect in new[] {
                        new Rectangle(378, 20, 716, 205),
                        new Rectangle(378, 235, 716, 215),
                        new Rectangle(378, 460, 716, 128) })
                    PaintCard(e.Graphics, rect);
            };

            var identityTitle = Label("玩家与实例", 26, 24, 260);
            identityTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            tab.Controls.Add(identityTitle);
            var avatar = new AvatarBadge { Location = new Point(26, 78) };
            tab.Controls.Add(avatar);
            var playerHeading = Label("离线玩家", 106, 82, 220);
            playerHeading.Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
            tab.Controls.Add(playerHeading);
            var offlineBadge = Label("●  可自定义昵称", 106, 111, 220);
            offlineBadge.ForeColor = Accent;
            tab.Controls.Add(offlineBadge);
            tab.Controls.Add(Label("玩家 ID", 26, 169, 260));
            nameBox.Location = new Point(26, 199);
            nameBox.Size = new Size(313, 27);
            nameBox.MaxLength = 16;
            nameBox.HandleCreated += delegate { SendMessage(nameBox.Handle, 0x1501, new IntPtr(1), "尽量保持英文"); };
            nameBox.TextChanged += delegate { UpdatePlayerIdValidation(); };
            tab.Controls.Add(nameBox);
            nameErrorLabel.Location = new Point(26, 231);
            nameErrorLabel.Size = new Size(315, 25);
            nameErrorLabel.ForeColor = Color.Firebrick;
            tab.Controls.Add(nameErrorLabel);

            tab.Controls.Add(Label("游戏实例", 26, 269, 260));
            gamePicker.Text = "选择已安装的游戏实例";
            gamePicker.Location = new Point(26, 298);
            gamePicker.Size = new Size(270, 36);
            gamePicker.TextAlign = ContentAlignment.MiddleLeft;
            gamePicker.BackColor = Color.White;
            gamePicker.ForeColor = Ink;
            gamePicker.FlatStyle = FlatStyle.Flat;
            gamePicker.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            gamePicker.Click += delegate { ToggleGamePicker(); };
            tab.Controls.Add(gamePicker);
            gamePickerArrow.Text = "▼";
            gamePickerArrow.Location = new Point(296, 298);
            gamePickerArrow.Size = new Size(43, 36);
            gamePickerArrow.BackColor = Color.White;
            gamePickerArrow.FlatStyle = FlatStyle.Flat;
            gamePickerArrow.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            gamePickerArrow.Click += delegate { ToggleGamePicker(); };
            tab.Controls.Add(gamePickerArrow);
            gamePickerHint.Location = new Point(26, 343);
            gamePickerHint.Size = new Size(313, 40);
            gamePickerHint.ForeColor = Color.FromArgb(107, 127, 149);
            gamePickerHint.Text = "尚未选择实例，可在右侧扫描本地游戏。";
            tab.Controls.Add(gamePickerHint);
            instanceSettingsButton.Text = "设置当前实例的内存与分辨率…";
            instanceSettingsButton.Location = new Point(26, 384);
            instanceSettingsButton.Size = new Size(313, 35);
            instanceSettingsButton.FlatStyle = FlatStyle.Flat;
            instanceSettingsButton.BackColor = Color.White;
            instanceSettingsButton.Enabled = false;
            instanceSettingsButton.Click += delegate { EditInstanceLaunchSettings(); };
            tab.Controls.Add(instanceSettingsButton);
            var launchCredit = new LinkLabel { Text = "布局参考 PCL · 龙腾猫跃（非官方）",
                Location = new Point(26, 427), Size = new Size(313, 24),
                Font = new Font("Microsoft YaHei UI", 8F), LinkColor = Color.FromArgb(76, 116, 157),
                ActiveLinkColor = Accent, BackColor = Color.White };
            launchCredit.LinkClicked += delegate { OpenPclProject(); };
            tab.Controls.Add(launchCredit);
            var identityNote = Label("离线身份不能进入开启正版验证的服务器。", 26, 456, 313);
            identityNote.ForeColor = Color.DimGray;
            tab.Controls.Add(identityNote);
            var launch = Button("▶  启动游戏", 26, 508, 313);
            launch.Size = new Size(313, 58);
            StylePrimary(launch);
            launch.Click += delegate { StartGame(); };
            tab.Controls.Add(launch);
            var newGameButton = Button("＋  新游戏", 26, 576, 151);
            newGameButton.Size = new Size(151, 42);
            newGameButton.Click += delegate { tabs.SelectedIndex = 1; SetLibraryMode(true); };
            tab.Controls.Add(newGameButton);
            importPackButton.Text = "↓  导入整合包";
            importPackButton.Location = new Point(188, 576);
            importPackButton.Size = new Size(151, 42);
            importPackButton.FlatStyle = FlatStyle.Flat;
            importPackButton.BackColor = Color.White;
            importPackButton.Click += async delegate { await ImportPack(); };
            tab.Controls.Add(importPackButton);
            importStatus.Location = new Point(26, 614);
            importStatus.Size = new Size(313, 23);
            importStatus.ForeColor = Color.DimGray;
            tab.Controls.Add(importStatus);

            var folderHeading = Label("本地游戏", 402, 36, 260);
            folderHeading.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            tab.Controls.Add(folderHeading);
            tab.Controls.Add(Label("选择完整游戏目录，扫描其中的可用版本", 402, 72, 500));
            rootBox.Location = new Point(402, 101);
            rootBox.Size = new Size(521, 27);
            tab.Controls.Add(rootBox);
            var browse = Button("浏览…", 944, 98, 124);
            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择包含 versions、libraries、assets 的 .minecraft 根目录";
                    if (Directory.Exists(rootBox.Text)) dialog.SelectedPath = rootBox.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    { rootBox.Text = dialog.SelectedPath; RevealHiddenProfilesForRoot(GameRoot); ScanVersions(); }
                }
            };
            tab.Controls.Add(browse);
            tab.Controls.Add(Label("游戏版本", 402, 142, 180));
            versionBox.Location = new Point(402, 168);
            versionBox.Size = new Size(521, 27);
            versionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            tab.Controls.Add(versionBox);
            var scan = Button("扫描版本", 944, 165, 124);
            scan.Click += delegate { RevealHiddenProfilesForRoot(GameRoot); ScanVersions(); };
            tab.Controls.Add(scan);

            var settingsHeading = Label("全局默认 · 内存分配", 402, 249, 260);
            settingsHeading.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            settingsHeading.ForeColor = Accent;
            tab.Controls.Add(settingsHeading);
            var settingsNote = Label("实例可单独覆盖；自动模式每次启动前重新计算。", 665, 251, 390);
            settingsNote.ForeColor = Color.FromArgb(107, 127, 149);
            tab.Controls.Add(settingsNote);
            automaticMemory.Text = "自动分配";
            automaticMemory.Location = new Point(402, 281);
            automaticMemory.Size = new Size(132, 27);
            automaticMemory.BackColor = Color.White;
            automaticMemory.Checked = true;
            automaticMemory.CheckedChanged += delegate { UpdateMemoryMode(); };
            tab.Controls.Add(automaticMemory);
            customMemory.Text = "自定义";
            customMemory.Location = new Point(402, 316);
            customMemory.Size = new Size(132, 27);
            customMemory.BackColor = Color.White;
            customMemory.CheckedChanged += delegate { UpdateMemoryMode(); };
            tab.Controls.Add(customMemory);
            memorySlider.Location = new Point(535, 311);
            memorySlider.Size = new Size(353, 42);
            memorySlider.BackColor = Color.White;
            memorySlider.Minimum = 1024;
            memorySlider.Maximum = 16384;
            memorySlider.TickStyle = TickStyle.None;
            memorySlider.SmallChange = 256;
            memorySlider.LargeChange = 1024;
            memorySlider.Value = 4096;
            memorySlider.ValueChanged += delegate
            {
                if (memoryMbBox.Value != memorySlider.Value) memoryMbBox.Value = memorySlider.Value;
            };
            tab.Controls.Add(memorySlider);
            memoryMbBox.Location = new Point(902, 316);
            memoryMbBox.Size = new Size(116, 27);
            memoryMbBox.Minimum = 1024;
            memoryMbBox.Maximum = 65536;
            memoryMbBox.Increment = 256;
            memoryMbBox.Value = 4096;
            memoryMbBox.ValueChanged += delegate
            {
                int sliderValue = Math.Max(memorySlider.Minimum,
                    Math.Min(memorySlider.Maximum, (int)memoryMbBox.Value));
                if (memorySlider.Value != sliderValue) memorySlider.Value = sliderValue;
                UpdateMemoryDisplay();
            };
            tab.Controls.Add(memoryMbBox);
            var mbUnit = Label("MB", 1021, 318, 38);
            mbUnit.ForeColor = Color.FromArgb(107, 127, 149);
            tab.Controls.Add(mbUnit);
            var usedTitle = Label("已使用内存", 402, 361, 200);
            usedTitle.ForeColor = Color.FromArgb(107, 127, 149);
            tab.Controls.Add(usedTitle);
            var allocatedTitle = Label("全局默认预览", 785, 361, 220);
            allocatedTitle.ForeColor = Color.FromArgb(107, 127, 149);
            tab.Controls.Add(allocatedTitle);
            memoryBar.Location = new Point(402, 387);
            memoryBar.Size = new Size(650, 8);
            tab.Controls.Add(memoryBar);
            memoryUsedValue.Location = new Point(402, 401);
            memoryUsedValue.Size = new Size(320, 26);
            memoryUsedValue.Font = new Font("Microsoft YaHei UI", 10F);
            tab.Controls.Add(memoryUsedValue);
            memoryGameValue.Location = new Point(785, 401);
            memoryGameValue.Size = new Size(267, 26);
            memoryGameValue.Font = new Font("Microsoft YaHei UI", 10F);
            tab.Controls.Add(memoryGameValue);

            var statusHeading = Label("全局默认 · 窗口与启动", 402, 474, 480);
            statusHeading.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            tab.Controls.Add(statusHeading);
            customResolution.Text = "自定义启动分辨率";
            customResolution.Location = new Point(402, 505);
            customResolution.Size = new Size(190, 28);
            customResolution.CheckedChanged += delegate { widthBox.Enabled = heightBox.Enabled = customResolution.Checked; };
            tab.Controls.Add(customResolution);
            tab.Controls.Add(Label("宽度", 606, 508, 48));
            widthBox.Location = new Point(658, 505);
            widthBox.Size = new Size(124, 28);
            widthBox.Minimum = 640; widthBox.Maximum = 7680; widthBox.Value = 1280;
            tab.Controls.Add(widthBox);
            tab.Controls.Add(Label("高度", 804, 508, 48));
            heightBox.Location = new Point(856, 505);
            heightBox.Size = new Size(124, 28);
            heightBox.Minimum = 480; heightBox.Maximum = 4320; heightBox.Value = 720;
            tab.Controls.Add(heightBox);
            widthBox.Enabled = heightBox.Enabled = false;
            javaLabel.Location = new Point(402, 545);
            javaLabel.Size = new Size(650, 33);
            javaLabel.ForeColor = Color.FromArgb(43, 88, 140);
            tab.Controls.Add(javaLabel);
            UpdateMemoryMode();

            gamePickerList.Location = new Point(26, 334);
            gamePickerList.Size = new Size(313, 190);
            gamePickerList.AutoScroll = true;
            gamePickerList.BackColor = Color.White;
            gamePickerList.BorderStyle = BorderStyle.FixedSingle;
            gamePickerList.Visible = false;
            tab.Controls.Add(gamePickerList);
            identityRail.SendToBack();
            gamePickerList.BringToFront();
        }

        private void AddContentPage(TabControl tabs, string title, string folder, string caption, string[] extensions, string filter)
        {
            var tab = new TabPage(title);
            tab.BackColor = BackColor;
            tabs.TabPages.Add(tab);
            var page = new ContentPage { Folder = folder, Extensions = extensions, Filter = filter };
            pages.Add(page);

            page.InstanceLabel = Label("当前游戏：未选择实例", 22, 20, 840);
            page.InstanceLabel.Font = navigationBold;
            tab.Controls.Add(page.InstanceLabel);
            page.Location = Label("请选择游戏目录和版本。", 22, 50, 840);
            page.Location.ForeColor = Color.DimGray;
            tab.Controls.Add(page.Location);
            page.Search = new TextBox { Location = new Point(22, 90), Size = new Size(495, 27) };
            page.Search.HandleCreated += delegate { SendMessage(page.Search.Handle, 0x1501, new IntPtr(1), "搜索文件名"); };
            page.SearchTimer = new System.Windows.Forms.Timer { Interval = 160 };
            page.SearchTimer.Tick += delegate { page.SearchTimer.Stop(); RefreshContent(page); };
            page.Search.TextChanged += delegate { page.SearchTimer.Stop(); page.SearchTimer.Start(); };
            tab.Disposed += delegate { page.SearchTimer.Dispose(); };
            tab.Controls.Add(page.Search);
            var refresh = Button("刷新", 535, 87, 100);
            refresh.Click += delegate { RefreshContent(page); };
            tab.Controls.Add(refresh);
            var import = Button("导入文件", 650, 87, 100);
            import.Click += delegate { ImportFiles(page); };
            tab.Controls.Add(import);
            var open = Button("打开文件夹", 765, 87, 100);
            open.Click += delegate { OpenFolder(page); };
            tab.Controls.Add(open);

            page.List = new ListView();
            page.List.Location = new Point(22, 133);
            page.List.Size = new Size(843, 360);
            page.List.View = View.Details;
            page.List.FullRowSelect = true;
            page.List.GridLines = true;
            page.List.Columns.Add("文件名", 440);
            page.List.Columns.Add("信息", 270);
            page.List.Columns.Add("大小", 80);
            page.List.DoubleClick += delegate
            {
                if (page.List.SelectedItems.Count == 0) return;
                var item = page.List.SelectedItems[0];
                if (item.Tag is string && File.Exists((string)item.Tag))
                    Process.Start("explorer.exe", "/select,\"" + item.Tag + "\"");
            };
            DragEventHandler dragEnter = delegate(object sender, DragEventArgs args)
            {
                var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
                args.Effect = GameDirectory() != null && paths != null &&
                    Array.Exists(paths, path => File.Exists(path) && MatchesExtension(path, page.Extensions)) ?
                    DragDropEffects.Copy : DragDropEffects.None;
            };
            DragEventHandler dragDrop = delegate(object sender, DragEventArgs args)
            {
                var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null) ImportPaths(page, paths);
            };
            tab.AllowDrop = true;
            page.List.AllowDrop = true;
            tab.DragEnter += dragEnter;
            tab.DragDrop += dragDrop;
            page.List.DragEnter += dragEnter;
            page.List.DragDrop += dragDrop;
            tab.Controls.Add(page.List);
            page.EmptyState = new Label { Text = "请先选择游戏实例\n\n选好实例后，可在这里管理" + title + "，也支持拖入文件。",
                Location = new Point(235, 268), Size = new Size(430, 95),
                TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(105, 127, 151),
                Font = new Font("Microsoft YaHei UI", 10F), BackColor = Color.White };
            tab.Controls.Add(page.EmptyState);
            page.EmptyState.BringToFront();
            var dropHint = Label("可将对应文件拖到上方列表中添加；重名文件不会覆盖。", 22, 501, 840);
            dropHint.ForeColor = Color.DimGray;
            tab.Controls.Add(dropHint);
            if (folder == "mods")
            {
                var audit = Button("检查依赖与冲突", 22, 555, 180);
                audit.Click += async delegate { await AuditMods(); };
                tab.Controls.Add(audit);
                var updates = Button("检查更新", 216, 555, 140);
                updates.Click += async delegate { await CheckModUpdates(); };
                tab.Controls.Add(updates);
                var browse = Button("在线搜索兼容模组", 370, 555, 190);
                browse.Click += delegate { BrowseCompatibleMods(); };
                tab.Controls.Add(browse);
                var share = Button("导出联机整合包", 575, 555, 210);
                share.Click += delegate { PrepareLan(false); };
                tab.Controls.Add(share);
                page.AnalysisLabel = Label("按当前实例的游戏版本与加载器筛选；在线操作仅在点击后联网。", 22, 599, 840);
                page.AnalysisLabel.ForeColor = Color.FromArgb(80, 112, 145);
                tab.Controls.Add(page.AnalysisLabel);
            }
            AddCard(tab, 14, 10, 890, 114);
            AddCard(tab, 14, 128, 890, 420);
            foreach (Control child in tab.Controls)
            {
                if (child == page.List) continue;
                child.AllowDrop = true;
                child.DragEnter += dragEnter;
                child.DragDrop += dragDrop;
            }
        }

        private void AddGameListPage(TabControl tabs)
        {
            var tab = new TabPage("游戏列表");
            tab.BackColor = BackColor;
            tabs.TabPages.Add(tab);
            tab.Controls.Add(Label("已扫描的本地游戏与导入的整合包", 22, 19, 600));
            var hint = Label("支持完整离线 ZIP 和 .mrpack；在线包会下载资源并自动安装 Minecraft / Fabric。", 22, 48, 830);
            hint.ForeColor = Color.DimGray;
            tab.Controls.Add(hint);

            tab.Controls.Add(Label("搜索游戏", 22, 84, 100));
            profileSearch.Location = new Point(115, 82);
            profileSearch.Size = new Size(475, 27);
            profileSearch.TextChanged += delegate { RefreshProfiles(); };
            tab.Controls.Add(profileSearch);
            var scanFolder = Button("浏览并扫描目录", 640, 79, 225);
            scanFolder.Click += delegate { ScanLocalFolder(); };
            tab.Controls.Add(scanFolder);

            profileList.Location = new Point(22, 129);
            profileList.Size = new Size(843, 337);
            profileList.View = View.Details;
            profileList.FullRowSelect = true;
            profileList.GridLines = true;
            profileList.MultiSelect = false;
            profileList.Columns.Add("名称", 220);
            profileList.Columns.Add("游戏版本", 170);
            profileList.Columns.Add("位置", 310);
            profileList.Columns.Add("来源", 90);
            profileList.DoubleClick += delegate { SelectProfile(); };
            tab.Controls.Add(profileList);

            var select = Button("选中并切换", 22, 480, 145);
            select.Click += delegate { SelectProfile(); };
            tab.Controls.Add(select);
            var start = Button("启动选中", 179, 480, 130);
            StylePrimary(start);
            start.Click += delegate { if (SelectProfile()) StartGame(); };
            tab.Controls.Add(start);
            importPackButton.Text = "导入整合包";
            importPackButton.Location = new Point(505, 480);
            importPackButton.Size = new Size(170, 31);
            StylePrimary(importPackButton);
            importPackButton.Click += async delegate { await ImportPack(); };
            tab.Controls.Add(importPackButton);
            var remove = Button("移除列表记录", 687, 480, 178);
            remove.Click += delegate { RemoveProfile(); };
            tab.Controls.Add(remove);
            importStatus.Location = new Point(22, 515);
            importStatus.Size = new Size(843, 24);
            importStatus.ForeColor = Color.DimGray;
            tab.Controls.Add(importStatus);
            AddCard(tab, 14, 10, 890, 110);
            AddCard(tab, 14, 124, 890, 420);
        }

        private string GameLibraryDirectory { get { return Path.Combine(home, "game-library"); } }
        private string DefaultInstancesDirectory { get { return Path.Combine(home, "instances"); } }

        private void BuildSettingsPage(TabControl owner)
        {
            var tab = new TabPage("启动器设置") { BackColor = Canvas };
            owner.TabPages.Add(tab);
            var heading = Label("启动器设置", 36, 29, 790);
            heading.Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
            heading.ForeColor = Accent;
            heading.Size = new Size(790, 36);
            tab.Controls.Add(heading);
            tab.Controls.Add(Label("版本信息", 36, 92, 780));
            var version = Label("Z启动器 · 离线版 1.7.0", 36, 126, 790);
            version.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            version.ForeColor = Ink;
            version.Size = new Size(790, 32);
            tab.Controls.Add(version);
            var languageHeading = Label("界面语言", 36, 215, 760);
            languageHeading.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            languageHeading.ForeColor = Accent;
            tab.Controls.Add(languageHeading);
            var language = new ComboBox { Location = new Point(36, 254), Size = new Size(285, 30),
                DropDownStyle = ComboBoxStyle.DropDownList };
            language.Items.AddRange(new object[] { "简体中文", "English" });
            language.SelectedIndex = Localization.IsEnglish ? 1 : 0;
            language.SelectedIndexChanged += delegate { Localization.SetEnglish(language.SelectedIndex == 1); };
            tab.Controls.Add(language);
            var note = Label("修改后立即生效，并在下次启动时保持。", 36, 301, 770);
            note.Size = new Size(770, 32);
            note.ForeColor = Color.FromArgb(96, 119, 144);
            tab.Controls.Add(note);
            var future = Label("更多设置将在后续版本加入。", 36, 395, 770);
            future.Size = new Size(770, 32);
            future.ForeColor = Color.FromArgb(107, 127, 149);
            tab.Controls.Add(future);
            AddCard(tab, 14, 10, 890, 175);
            AddCard(tab, 14, 199, 890, 158);
            AddCard(tab, 14, 375, 890, 76);
        }

        private void AddGameLibraryPage(TabControl tabs)
        {
            var tab = new TabPage("游戏资源库") { BackColor = BackColor };
            tabs.TabPages.Add(tab);
            libraryTitle = Label("将完整游戏 ZIP 放进启动器目录的 game-library 文件夹", 22, 19, 800);
            tab.Controls.Add(libraryTitle);
            var hint = Label("选好游戏和加载器后，点击创建并选择实例保存位置；资源 ZIP 始终保持原样。", 22, 48, 850);
            hint.ForeColor = Color.DimGray;
            tab.Controls.Add(hint);
            libraryHint = hint;
            var open = Button("打开资源库文件夹", 22, 83, 190);
            open.Click += delegate { Directory.CreateDirectory(GameLibraryDirectory); Process.Start("explorer.exe", GameLibraryDirectory); };
            tab.Controls.Add(open);
            var refresh = Button("刷新资源列表", 226, 83, 150);
            refresh.Click += async delegate { await RefreshGamePackages(); };
            tab.Controls.Add(refresh);
            localOpenButton = open;
            localRefreshButton = refresh;
            localTabButton = Button("本机资源", 400, 83, 132);
            officialTabButton = Button("官方版本", 541, 83, 132);
            localTabButton.Click += delegate { SetLibraryMode(false); };
            officialTabButton.Click += delegate { SetLibraryMode(true); };
            tab.Controls.Add(localTabButton);
            tab.Controls.Add(officialTabButton);
            officialLoadButton.Text = "加载官方列表";
            officialLoadButton.Location = new Point(700, 83);
            officialLoadButton.Size = new Size(165, 36);
            officialLoadButton.FlatStyle = FlatStyle.Flat;
            officialLoadButton.BackColor = Color.White;
            officialLoadButton.ForeColor = Ink;
            officialLoadButton.FlatAppearance.BorderColor = Color.FromArgb(159, 196, 228);
            officialLoadButton.Cursor = Cursors.Hand;
            officialLoadButton.Click += async delegate { await LoadOfficialVersions(); };
            tab.Controls.Add(officialLoadButton);

            packageList.Location = new Point(22, 133);
            packageList.Size = new Size(843, 215);
            packageList.View = View.Details;
            packageList.FullRowSelect = true;
            packageList.MultiSelect = false;
            packageList.ShowItemToolTips = true;
            packageList.Columns.Add("游戏 ZIP", 365);
            packageList.Columns.Add("可用版本", 225);
            packageList.Columns.Add("状态", 155);
            packageList.Columns.Add("ZIP 大小", 90);
            packageList.SelectedIndexChanged += delegate { UpdatePackageSelection(); };
            tab.Controls.Add(packageList);
            packageEmptyState.Text = "资源库中还没有游戏 ZIP\n\n把完整游戏压缩包放入 game-library 文件夹，然后点击“刷新资源列表”。";
            packageEmptyState.Location = new Point(210, 177);
            packageEmptyState.Size = new Size(500, 112);
            packageEmptyState.TextAlign = ContentAlignment.MiddleCenter;
            packageEmptyState.ForeColor = Color.FromArgb(105, 127, 151);
            packageEmptyState.Font = new Font("Microsoft YaHei UI", 10F);
            packageEmptyState.BackColor = Color.White;
            tab.Controls.Add(packageEmptyState);
            packageEmptyState.BringToFront();

            tab.Controls.Add(Label("默认保存位置", 22, 365, 100));
            instanceLocationBox.Location = new Point(135, 363);
            instanceLocationBox.Size = new Size(575, 27);
            tab.Controls.Add(instanceLocationBox);
            var browseLocation = Button("浏览…", 733, 360, 132);
            browseLocation.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择新游戏实例要保存的文件夹；启动器会在其中创建独立的 game-... 子目录";
                    if (Directory.Exists(instanceLocationBox.Text)) dialog.SelectedPath = instanceLocationBox.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK) instanceLocationBox.Text = dialog.SelectedPath;
                }
            };
            tab.Controls.Add(browseLocation);

            tab.Controls.Add(Label("启动版本", 22, 415, 100));
            packageVersionBox.Location = new Point(125, 413);
            packageVersionBox.Size = new Size(260, 27);
            packageVersionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            packageVersionBox.SelectedIndexChanged += async delegate { await RefreshLoaderVersions(); };
            tab.Controls.Add(packageVersionBox);
            tab.Controls.Add(Label("实例名称", 410, 415, 100));
            instanceNameBox.Location = new Point(510, 413);
            instanceNameBox.Size = new Size(355, 27);
            tab.Controls.Add(instanceNameBox);
            tab.Controls.Add(Label("模组加载器", 22, 459, 100));
            loaderBox.Location = new Point(125, 457);
            loaderBox.Size = new Size(260, 27);
            loaderBox.DropDownStyle = ComboBoxStyle.DropDownList;
            loaderBox.Items.AddRange(new object[] { "不安装（原版）", "Fabric", "Forge", "NeoForge" });
            loaderBox.SelectedIndex = 0;
            loaderBox.SelectedIndexChanged += async delegate { await RefreshLoaderVersions(); };
            tab.Controls.Add(loaderBox);
            tab.Controls.Add(Label("加载器版本", 410, 459, 100));
            loaderVersionBox.Location = new Point(510, 457);
            loaderVersionBox.Size = new Size(355, 27);
            loaderVersionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            tab.Controls.Add(loaderVersionBox);
            fabricApiCheck.Text = "同时安装 Fabric API";
            fabricApiCheck.Location = new Point(22, 500);
            fabricApiCheck.Size = new Size(240, 27);
            fabricApiCheck.Checked = true;
            fabricApiCheck.CheckedChanged += delegate { fabricApiVersionBox.Enabled = fabricApiCheck.Enabled && fabricApiCheck.Checked; };
            tab.Controls.Add(fabricApiCheck);
            tab.Controls.Add(Label("Fabric API 版本", 410, 503, 110));
            fabricApiVersionBox.Location = new Point(530, 501);
            fabricApiVersionBox.Size = new Size(335, 27);
            fabricApiVersionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            tab.Controls.Add(fabricApiVersionBox);
            createInstanceButton.Text = "创建独立实例";
            createInstanceButton.Location = new Point(685, 550);
            createInstanceButton.Size = new Size(180, 42);
            createInstanceButton.FlatStyle = FlatStyle.Flat;
            createInstanceButton.Cursor = Cursors.Hand;
            StylePrimary(createInstanceButton);
            createInstanceButton.Click += async delegate { await CreateGameInstance(); };
            tab.Controls.Add(createInstanceButton);
            packageStatus.Location = new Point(22, 551);
            packageStatus.Size = new Size(650, 44);
            packageStatus.ForeColor = Color.DimGray;
            packageStatus.Text = "请选择游戏 ZIP；创建实例不会修改原始 ZIP。";
            tab.Controls.Add(packageStatus);
            AddCard(tab, 14, 10, 890, 110);
            AddCard(tab, 14, 124, 890, 475);
            BuildOfficialPanel(tab);
            SetLibraryMode(false);
        }

        private void BuildOfficialPanel(TabPage tab)
        {
            officialPanel.Location = new Point(14, 124);
            officialPanel.Size = new Size(890, 475);
            officialPanel.BackColor = Color.White;
            officialPanel.BorderStyle = BorderStyle.FixedSingle;
            tab.Controls.Add(officialPanel);
            officialPanel.Controls.Add(Label("搜索版本", 12, 13, 80));
            officialSearch.Location = new Point(96, 11);
            officialSearch.Size = new Size(310, 27);
            officialSearch.TextChanged += delegate { RefreshOfficialRows(); };
            officialPanel.Controls.Add(officialSearch);
            officialPanel.Controls.Add(Label("类型", 430, 13, 45));
            officialType.Location = new Point(480, 10);
            officialType.Size = new Size(170, 28);
            officialType.DropDownStyle = ComboBoxStyle.DropDownList;
            officialType.Items.AddRange(new object[] { "正式版", "快照版", "旧版本", "全部" });
            officialType.SelectedIndex = 0;
            officialType.SelectedIndexChanged += delegate { RefreshOfficialRows(); };
            officialPanel.Controls.Add(officialType);
            officialPanel.Controls.Add(Label("下载后存入 game-library", 665, 13, 205));
            officialList.Location = new Point(9, 48);
            officialList.Size = new Size(870, 310);
            officialList.View = View.Details;
            officialList.FullRowSelect = true;
            officialList.MultiSelect = false;
            officialList.Columns.Add("官方版本", 220);
            officialList.Columns.Add("类型", 150);
            officialList.Columns.Add("发布时间", 260);
            officialList.Columns.Add("本机状态", 205);
            officialList.SelectedIndexChanged += delegate { UpdateOfficialSelection(); };
            officialPanel.Controls.Add(officialList);
            officialEmptyLoadButton.Text = "加载官方版本列表";
            officialEmptyLoadButton.Location = new Point(341, 180);
            officialEmptyLoadButton.Size = new Size(208, 44);
            officialEmptyLoadButton.FlatStyle = FlatStyle.Flat;
            officialEmptyLoadButton.Cursor = Cursors.Hand;
            StylePrimary(officialEmptyLoadButton);
            officialEmptyLoadButton.Click += async delegate { await LoadOfficialVersions(); };
            officialPanel.Controls.Add(officialEmptyLoadButton);
            officialEmptyLoadButton.BringToFront();
            officialStatus.Location = new Point(16, 367);
            officialStatus.Size = new Size(660, 48);
            officialStatus.ForeColor = Color.FromArgb(72, 106, 145);
            officialStatus.Text = "点击“加载官方列表”后显示版本；选择版本并点击下载时才会获取完整游戏文件。";
            officialPanel.Controls.Add(officialStatus);
            officialProgress.Location = new Point(16, 430);
            officialProgress.Size = new Size(655, 13);
            officialProgress.Style = ProgressBarStyle.Marquee;
            officialProgress.Visible = false;
            officialPanel.Controls.Add(officialProgress);
            officialDownloadButton.Text = "下载所选版本";
            officialDownloadButton.Location = new Point(690, 403);
            officialDownloadButton.Size = new Size(180, 42);
            officialDownloadButton.FlatStyle = FlatStyle.Flat;
            officialDownloadButton.Cursor = Cursors.Hand;
            StylePrimary(officialDownloadButton);
            officialDownloadButton.Click += async delegate { await DownloadOfficialVersion(); };
            officialPanel.Controls.Add(officialDownloadButton);
            officialPanel.BringToFront();
        }

        private void SetLibraryMode(bool official)
        {
            officialMode = official;
            libraryTitle.Text = official ? "从 Minecraft 官方版本列表选择并下载游戏本体" :
                "将完整游戏 ZIP 放进启动器目录的 game-library 文件夹";
            libraryHint.Text = official ?
                "加载列表只读取版本信息；选定并点击下载后，完整游戏资源才会保存到 game-library。" :
                "选好游戏和加载器后，点击创建并选择实例保存位置；资源 ZIP 始终保持原样。";
            officialPanel.Visible = official;
            officialLoadButton.Visible = official;
            localOpenButton.Visible = !official;
            localRefreshButton.Visible = !official;
            localTabButton.BackColor = official ? Color.White : Accent;
            localTabButton.ForeColor = official ? Accent : Color.White;
            officialTabButton.BackColor = official ? Accent : Color.White;
            officialTabButton.ForeColor = official ? Color.White : Accent;
            if (official) officialPanel.BringToFront();
            UpdateOfficialEmptyAction();
            UpdateOfficialSelection();
        }

        private void UpdateOfficialEmptyAction()
        {
            officialEmptyLoadButton.Visible = officialMode && !officialListLoading && officialVersions.Count == 0;
            officialEmptyLoadButton.Enabled = !installingGamePackage;
        }

        private void RefreshOfficialRows()
        {
            if (officialType.SelectedIndex < 0) return;
            var selected = officialList.SelectedItems.Count == 0 ? "" :
                ((OfficialVersion)officialList.SelectedItems[0].Tag).id;
            var query = officialSearch.Text.Trim();
            officialList.BeginUpdate();
            try
            {
                officialList.Items.Clear();
                foreach (var version in officialVersions)
                {
                    if (version == null || String.IsNullOrWhiteSpace(version.id)) continue;
                    if (query.Length > 0 && version.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool match = officialType.SelectedIndex == 3 ||
                        (officialType.SelectedIndex == 0 && version.type == "release") ||
                        (officialType.SelectedIndex == 1 && version.type == "snapshot") ||
                        (officialType.SelectedIndex == 2 && version.type != "release" && version.type != "snapshot");
                    if (!match) continue;
                    var row = new ListViewItem(new[] { version.id, Localization.T(version.type == "release" ? "正式版" :
                        version.type == "snapshot" ? "快照版" : "旧版本"), version.releaseTime ?? "",
                        Localization.T(localVersionIds.Contains(version.id) ? "已有本机资源" : "可下载") });
                    row.Tag = version;
                    officialList.Items.Add(row);
                    if (version.id == selected) row.Selected = true;
                }
            }
            finally { officialList.EndUpdate(); }
            UpdateOfficialEmptyAction();
            UpdateOfficialSelection();
        }

        private void UpdateOfficialSelection()
        {
            var version = officialList.SelectedItems.Count == 0 ? null :
                officialList.SelectedItems[0].Tag as OfficialVersion;
            officialDownloadButton.Enabled = !installingGamePackage && version != null &&
                !localVersionIds.Contains(version.id);
            if (version != null && !installingGamePackage)
                officialStatus.Text = localVersionIds.Contains(version.id) ?
                    "已有该版本资源，请勿重复下载；若需重新下载，请先删除 game-library 中对应 ZIP。" :
                    "已选 " + version.id + "。点击“下载所选版本”才会联网下载游戏本体、依赖库及资源。";
        }

        private async Task LoadOfficialVersions()
        {
            if (installingGamePackage || officialListLoading) return;
            officialListLoading = true;
            officialLoadButton.Enabled = false;
            UpdateOfficialEmptyAction();
            officialStatus.Text = "正在读取 Mojang 官方版本列表……";
            officialProgress.Visible = true;
            try
            {
                string raw = await Task.Run(() => RunOfficialHelper(null, "list"));
                if (IsDisposed) return;
                var listing = json.Deserialize<OfficialVersionList>(raw);
                if (listing == null || listing.versions == null) throw new InvalidDataException("官方版本列表为空。 ");
                officialVersions.Clear();
                officialVersions.AddRange(listing.versions);
                RefreshOfficialRows();
                officialStatus.Text = "已加载 " + officialVersions.Count + " 个官方版本；选择后点击下载。";
            }
            catch (Exception error)
            {
                if (!IsDisposed) officialStatus.Text = "读取官方版本失败：" + error.Message;
            }
            finally
            {
                if (!IsDisposed)
                {
                    officialListLoading = false;
                    officialProgress.Visible = false;
                    officialLoadButton.Enabled = true;
                    UpdateOfficialEmptyAction();
                }
            }
        }

        private async Task DownloadOfficialVersion(string requested = null)
        {
            if (installingGamePackage || officialListLoading)
            { Toast("请等待当前任务结束。"); return; }
            var version = officialList.Items.Cast<ListViewItem>()
                .Where(row => row.Selected)
                .Select(row => row.Tag as OfficialVersion)
                .FirstOrDefault(v => v != null && (requested == null || v.id == requested));
            if (version == null)
            { Toast("版本已变更，请重新选择。"); return; }
            if (localVersionIds.Contains(version.id))
            {
                MessageBox.Show(this, "已有该版本资源，请勿重复下载。需要下载，请先删除 game-library 里的对应版本。", "官方版本");
                return;
            }
            if (requested == null && MessageBox.Show(this, "从 Minecraft 官方下载 “" + version.id +
                "” 的游戏本体、依赖和资源，保存为 game-library 中的完整 ZIP？\n下载量可能较大。",
                "下载官方版本", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            OfficialDownloadResult downloaded = null;
            using (var progress = new OperationProgressForm("正在下载 " + version.id,
                "下载完成，现在我们就开始游戏吧", "现在开始", "暂时不了", CancelCurrentOperation))
            {
                var choice = progress.Run(this, async delegate
                {
                    BeginOperation(false);
                    officialDownloadButton.Enabled = false;
                    officialLoadButton.Enabled = false;
                    officialStatus.Text = "正在下载 " + version.id + "……";
                    try
                    {
                        var raw = await Task.Run(() => RunOfficialHelper(progress.ReportOfficial,
                            "download", version.id, GameLibraryDirectory));
                        CheckOperationCancelled();
                        downloaded = json.Deserialize<OfficialDownloadResult>(raw);
                        if (downloaded == null || !File.Exists(downloaded.path))
                            throw new InvalidDataException("下载结果缺少完整游戏 ZIP。 ");
                        progress.Report("正在校验下载结果…", 94);
                        var inspection = await Task.Run(() => GamePackageInstaller.Inspect(downloaded.path));
                        CheckOperationCancelled();
                        if (!inspection.IsValid) throw new InvalidDataException("下载后的 ZIP 未通过资源库检查：" + inspection.Error);
                        localVersionIds.Add(version.id);
                        RefreshOfficialRows();
                        officialStatus.Text = "下载完成：" + Path.GetFileName(downloaded.path) + "；可创建独立实例。";
                    }
                    finally
                    {
                        EndOperation();
                        officialLoadButton.Enabled = true;
                        UpdateOfficialSelection();
                    }
                });
                if (progress.Failure != null)
                {
                    officialStatus.Text = "下载失败：" + progress.Failure;
                    return;
                }
                if (progress.WasCancelled || downloaded == null)
                { officialStatus.Text = "已取消下载；已下载部分保留，下次选择同版本会续传。"; return; }
                if (choice == DialogResult.Yes) await InstallDownloadedVersion(downloaded.path);
                else await RefreshGamePackages();
            }
        }

        private async Task InstallDownloadedVersion(string archivePath)
        {
            tabs.SelectedIndex = 1;
            SetLibraryMode(false);
            var row = packageList.Items.Cast<ListViewItem>().FirstOrDefault(item =>
            {
                var package = item.Tag as GamePackageInfo;
                return package != null && String.Equals(package.ArchivePath, archivePath, StringComparison.OrdinalIgnoreCase);
            });
            if (row == null)
            {
                await RefreshGamePackages();
                row = packageList.Items.Cast<ListViewItem>().FirstOrDefault(item =>
                {
                    var package = item.Tag as GamePackageInfo;
                    return package != null && String.Equals(package.ArchivePath, archivePath, StringComparison.OrdinalIgnoreCase);
                });
            }
            if (row == null) { MessageBox.Show(this, "下载完成，但资源库没有找到该 ZIP。请刷新本机资源列表。", "创建实例"); return; }
            loaderBox.SelectedIndex = 0;
            row.Selected = true;
            row.Focused = true;
            row.EnsureVisible();
            if (packageVersionBox.SelectedItem == null)
            { MessageBox.Show(this, "下载的 ZIP 中没有可创建的游戏版本。", "创建实例"); return; }
            var gameVersion = packageVersionBox.SelectedItem.ToString();
            LoaderInstallChoice choice;
            using (var dialog = new LoaderSelectionForm(gameVersion, async kind =>
            {
                var raw = await Task.Run(() => RunLoaderHelper(null, "list", gameVersion, kind));
                return json.Deserialize<LoaderVersionResult>(raw);
            }))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                { packageStatus.Text = "已下载游戏 ZIP；可稍后在资源库中创建实例。"; return; }
                choice = dialog.Choice;
            }
            await CreateGameInstance(choice);
        }

        private async Task RefreshGamePackages()
        {
            int request = ++packageScanToken;
            packageList.Enabled = false;
            packageEmptyState.Text = "正在查找本地游戏 ZIP…";
            packageEmptyState.Visible = true;
            packageStatus.Text = "正在扫描游戏资源库，界面仍可继续使用……";
            try
            {
                var packages = await Task.Run(() =>
                {
                    Directory.CreateDirectory(GameLibraryDirectory);
                    return Directory.GetFiles(GameLibraryDirectory, "*.zip")
                        .Select(GamePackageInstaller.Inspect).ToList();
                });
                if (IsDisposed || request != packageScanToken) return;
                packageList.BeginUpdate();
                try
                {
                    packageList.Items.Clear();
                    foreach (var info in packages)
                    {
                        var size = new FileInfo(info.ArchivePath).Length / 1024d / 1024d;
                        var row = new ListViewItem(new[] { Path.GetFileName(info.ArchivePath),
                            String.Join(", ", info.Versions.ToArray()), Localization.T(info.IsValid ? "可创建实例" : "结构有误"),
                            size.ToString("F1") + " MB" });
                        row.Tag = info;
                        row.ToolTipText = info.IsValid ? info.ArchivePath : info.Error;
                        packageList.Items.Add(row);
                    }
                }
                finally { packageList.EndUpdate(); }
                localVersionIds.Clear();
                foreach (var package in packages)
                    if (package.IsValid)
                        foreach (var version in package.Versions) localVersionIds.Add(version);
                RefreshOfficialRows();
                packageEmptyState.Text = "资源库中还没有游戏 ZIP\n\n把完整游戏压缩包放入 game-library 文件夹，然后点击“刷新资源列表”。";
                packageEmptyState.Visible = packageList.Items.Count == 0;
                UpdatePackageSelection();
            }
            catch (Exception error)
            {
                if (!IsDisposed && request == packageScanToken)
                {
                    packageStatus.Text = "扫描资源库失败：" + error.Message;
                    packageEmptyState.Text = "扫描失败，请检查资源库文件夹是否可访问。";
                    packageEmptyState.Visible = true;
                }
            }
            finally { if (!IsDisposed && request == packageScanToken) packageList.Enabled = true; }
        }

        private void UpdatePackageSelection()
        {
            loaderRequestToken++;
            packageVersionBox.Items.Clear();
            loaderVersionBox.Items.Clear();
            fabricApiVersionBox.Items.Clear();
            createInstanceButton.Enabled = false;
            if (packageList.SelectedItems.Count == 0)
            {
                packageVersionBox.Enabled = false;
                instanceNameBox.Enabled = false;
                loaderBox.Enabled = false;
                loaderVersionBox.Enabled = false;
                fabricApiCheck.Enabled = false;
                fabricApiVersionBox.Enabled = false;
                packageStatus.Text = "请选择游戏 ZIP；创建实例不会修改原始 ZIP。";
                return;
            }
            var info = packageList.SelectedItems[0].Tag as GamePackageInfo;
            if (info == null) return;
            if (!info.IsValid)
            {
                packageVersionBox.Enabled = false;
                instanceNameBox.Enabled = false;
                loaderBox.Enabled = false;
                loaderVersionBox.Enabled = false;
                fabricApiCheck.Enabled = false;
                fabricApiVersionBox.Enabled = false;
                packageStatus.Text = info.Error;
                return;
            }
            packageVersionBox.Enabled = true;
            instanceNameBox.Enabled = true;
            foreach (var version in info.Versions) packageVersionBox.Items.Add(version);
            if (packageVersionBox.Items.Count > 0) packageVersionBox.SelectedIndex = 0;
            instanceNameBox.Text = Path.GetFileNameWithoutExtension(info.ArchivePath);
            packageStatus.Text = "解压后约 " + (info.UncompressedBytes / 1024d / 1024d).ToString("F0") +
                " MB；原始 ZIP 不会更改。";
            createInstanceButton.Enabled = true;
        }

        private string SelectedLoader
        {
            get { return loaderBox.SelectedIndex == 1 ? "fabric" : loaderBox.SelectedIndex == 2 ? "forge" :
                loaderBox.SelectedIndex == 3 ? "neoforge" : ""; }
        }

        private async Task RefreshLoaderVersions()
        {
            int request = ++loaderRequestToken;
            loaderVersionBox.Items.Clear();
            fabricApiVersionBox.Items.Clear();
            var info = packageList.SelectedItems.Count == 0 ? null : packageList.SelectedItems[0].Tag as GamePackageInfo;
            var version = packageVersionBox.SelectedItem == null ? "" : packageVersionBox.SelectedItem.ToString();
            if (info == null || !info.IsValid || String.IsNullOrEmpty(version))
            {
                loaderBox.Enabled = false;
                fabricApiCheck.Enabled = false;
                fabricApiVersionBox.Enabled = false;
                return;
            }
            string parent;
            bool inherited = info.VersionParents.TryGetValue(version, out parent) && !String.IsNullOrWhiteSpace(parent);
            loaderBox.Enabled = !inherited;
            if (inherited && loaderBox.SelectedIndex != 0)
            {
                loaderBox.SelectedIndex = 0;
                return;
            }
            var loader = SelectedLoader;
            fabricApiCheck.Enabled = loader == "fabric";
            fabricApiVersionBox.Enabled = loader == "fabric" && fabricApiCheck.Checked;
            loaderVersionBox.Enabled = loader.Length != 0;
            if (inherited)
            {
                packageStatus.Text = "所选版本已有加载器；要安装新加载器，请选同一 ZIP 中的原版游戏版本。";
                createInstanceButton.Enabled = true;
                return;
            }
            if (loader.Length == 0)
            {
                packageStatus.Text = "将按原版创建实例；原始 ZIP 不会更改。";
                createInstanceButton.Enabled = true;
                return;
            }
            createInstanceButton.Enabled = false;
            packageStatus.Text = "正在从官方源读取 " + (loader == "fabric" ? "Fabric" :
                loader == "forge" ? "Forge" : "NeoForge") + " 可用版本……";
            try
            {
                string raw = await Task.Run(() => RunLoaderHelper(null, "list", version, loader));
                if (request != loaderRequestToken || IsDisposed) return;
                var available = json.Deserialize<LoaderVersionResult>(raw);
                if (available == null || available.loader_versions == null || available.loader_versions.Count == 0)
                {
                    packageStatus.Text = "官方源没有提供此游戏版本的 " + loader + "；请选择其他加载器。";
                    return;
                }
                foreach (var item in available.loader_versions) loaderVersionBox.Items.Add(item);
                loaderVersionBox.SelectedIndex = 0;
                if (loader == "fabric" && available.fabric_api_versions != null)
                {
                    foreach (var item in available.fabric_api_versions) fabricApiVersionBox.Items.Add(item);
                    if (fabricApiVersionBox.Items.Count > 0) fabricApiVersionBox.SelectedIndex = 0;
                }
                if (loader == "fabric" && fabricApiVersionBox.Items.Count == 0)
                {
                    fabricApiCheck.Checked = false;
                    fabricApiCheck.Enabled = false;
                }
                packageStatus.Text = loader == "neoforge" && version == "1.20.1" ?
                    "NeoForged 1.20.1 是旧分支，安装后版本名沿用 forge 格式；已找到 " + loaderVersionBox.Items.Count + " 个版本。" :
                    "已找到 " + loaderVersionBox.Items.Count + " 个加载器版本" +
                    (loader == "fabric" ? "、" + fabricApiVersionBox.Items.Count + " 个 Fabric API 版本。" : "。");
                createInstanceButton.Enabled = true;
            }
            catch (Exception error)
            {
                if (request != loaderRequestToken || IsDisposed) return;
                packageStatus.Text = "读取官方版本失败：" + error.Message;
                createInstanceButton.Enabled = false;
            }
        }

        private async Task CreateGameInstance(LoaderInstallChoice explicitChoice = null)
        {
            if (installingGamePackage) return;
            if (packageList.SelectedItems.Count == 0 || packageVersionBox.SelectedItem == null) return;
            var info = packageList.SelectedItems[0].Tag as GamePackageInfo;
            if (info == null || !info.IsValid) return;
            var version = packageVersionBox.SelectedItem.ToString();
            var loader = explicitChoice == null ? SelectedLoader : explicitChoice.Loader;
            var loaderVersion = explicitChoice == null ?
                (loaderVersionBox.SelectedItem == null ? "" : loaderVersionBox.SelectedItem.ToString()) : explicitChoice.Version;
            var apiVersion = explicitChoice == null ?
                (loader == "fabric" && fabricApiCheck.Checked && fabricApiVersionBox.SelectedItem != null
                    ? fabricApiVersionBox.SelectedItem.ToString() : "") : explicitChoice.FabricApiVersion;
            if (loader.Length != 0 && loaderVersion.Length == 0)
            { MessageBox.Show(this, "请等待加载器版本列表加载完毕，并选择一个版本。", "创建游戏实例"); return; }
            var name = instanceNameBox.Text.Trim();
            if (name.Length == 0) name = Path.GetFileNameWithoutExtension(info.ArchivePath);
            string destination;
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择此游戏实例的保存文件夹；启动器将在其中创建独立的 game-... 子目录";
                dialog.ShowNewFolderButton = true;
                var preferred = instanceLocationBox.Text.Trim();
                dialog.SelectedPath = Directory.Exists(preferred) ? preferred :
                    Directory.Exists(DefaultInstancesDirectory) ? DefaultInstancesDirectory : home;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    packageStatus.Text = "已取消选择保存位置，未创建实例。";
                    return;
                }
                destination = dialog.SelectedPath;
            }
            try
            {
                if (String.IsNullOrWhiteSpace(destination) || !Path.IsPathRooted(destination) ||
                    !Directory.Exists(destination)) throw new InvalidDataException("请选择已存在的完整文件夹路径。");
                destination = Path.GetFullPath(destination);
                instanceLocationBox.Text = destination;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "实例保存位置无效：" + error.Message, "创建游戏实例");
                return;
            }
            var message = "从 “" + Path.GetFileName(info.ArchivePath) + "” 创建独立实例？\n版本：" + version +
                "\n加载器：" + (loader.Length == 0 ? "不安装" : loader + " " + loaderVersion) +
                (apiVersion.Length == 0 ? "" : "\nFabric API：" + apiVersion) +
                "\n名称：" + name + "\n保存到：" + destination + "\n原始 ZIP 不会被修改。";
            if (MessageBox.Show(this, message, "创建游戏实例", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                packageStatus.Text = "已取消创建，未修改游戏文件。";
                return;
            }
            GameProfile created = null;
            using (var progress = new OperationProgressForm("正在创建游戏实例",
                "游戏已经准备就绪", "启动游戏", "关闭", CancelCurrentOperation))
            {
                var choice = progress.Run(this, async delegate
                {
                    createInstanceButton.Enabled = false;
                    BeginOperation(false);
                    packageStatus.Text = loader.Length == 0 ? "正在解压和创建实例……" :
                        "正在创建实例并安装加载器……";
                    try
                    {
                        var token = operationToken.Token;
                        var installed = await Task.Run(() => GamePackageInstaller.Install(info.ArchivePath, version, destination,
                            loader.Length == 0 ? null : (Func<string, string, string, string>)((root, game, baseVersion) =>
                                InstallLoaderProcess(root, game, baseVersion, loader, loaderVersion, apiVersion,
                                    line => progress.Report(line))), token, progress.ReportInstall));
                        created = new GameProfile { name = name, root = installed.Root, version = installed.Version,
                            gameDir = installed.GameDirectory, source = "游戏 ZIP" };
                        AddProfile(created);
                        SaveProfiles();
                        RefreshProfiles();
                        if (!SelectProfile(created)) throw new InvalidDataException("新实例创建后无法选中。 ");
                        packageStatus.Text = "创建完成：" + name + "；已加入游戏列表。";
                    }
                    finally
                    {
                        EndOperation();
                        createInstanceButton.Enabled = true;
                    }
                });
                if (progress.Failure != null)
                { packageStatus.Text = "创建失败：" + progress.Failure; return; }
                if (progress.WasCancelled || created == null)
                { packageStatus.Text = "已取消创建实例；未完成的临时实例已清理。"; return; }
                if (choice == DialogResult.Yes)
                {
                    tabs.SelectedIndex = 0;
                    StartGame();
                }
            }
        }

        private static string HiddenProfileKey(GameProfile profile)
        {
            return Path.GetFullPath(profile.root).TrimEnd(Path.DirectorySeparatorChar) + "|" +
                profile.version + "|" + (String.IsNullOrWhiteSpace(profile.gameDir) ? "" :
                Path.GetFullPath(profile.gameDir).TrimEnd(Path.DirectorySeparatorChar));
        }

        private void LoadHiddenProfiles()
        {
            try
            {
                var path = Path.Combine(home, "hidden-profiles.json");
                if (!File.Exists(path)) return;
                var keys = json.Deserialize<List<string>>(File.ReadAllText(path, Encoding.UTF8));
                if (keys != null) foreach (var key in keys)
                    if (!String.IsNullOrWhiteSpace(key)) hiddenProfileKeys.Add(key);
            }
            catch { /* A damaged optional hide list must not prevent startup. */ }
        }

        private void SaveHiddenProfiles()
        {
            try
            {
                File.WriteAllText(Path.Combine(home, "hidden-profiles.json"),
                    json.Serialize(hiddenProfileKeys.ToList()), new UTF8Encoding(false));
            }
            catch (Exception error) { MessageBox.Show(this, "无法保存游戏列表隐藏记录：" + error.Message, "提示"); }
        }

        private void RevealHiddenProfilesForRoot(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) return;
            string fullRoot, prefix;
            try
            {
                fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                prefix = fullRoot + "|";
            }
            catch { return; }
            if (hiddenProfileKeys.RemoveWhere(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) > 0)
                SaveHiddenProfiles();
            if (!Path.GetFileName(fullRoot).Equals(".minecraft", StringComparison.OrdinalIgnoreCase)) return;
            var instance = Path.GetDirectoryName(fullRoot);
            if (instance == null || !File.Exists(Path.Combine(instance, ".zlauncher-instance"))) return;
            var location = Path.GetDirectoryName(instance);
            if (location != null) RecoverManagedProfiles(location);
        }

        private void LoadProfiles()
        {
            try
            {
                var path = Path.Combine(home, "profiles.json");
                if (File.Exists(path))
                {
                    var loaded = json.Deserialize<List<GameProfile>>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                        foreach (var profile in loaded)
                        {
                            if (profile == null) continue;
                            profile.root = ResolveStoredPath(profile.root);
                            profile.gameDir = ResolveStoredPath(profile.gameDir);
                            if (profile != null && !String.IsNullOrWhiteSpace(profile.root) && !String.IsNullOrWhiteSpace(profile.version))
                                AddProfile(profile);
                        }
                }
            }
            catch (Exception error) { MessageBox.Show(this, "游戏列表读取失败：" + error.Message, "提示"); }
            RefreshProfiles();
        }

        private void RecoverManagedProfiles(string specificLocation = null)
        {
            var directories = specificLocation == null ?
                new[] { DefaultInstancesDirectory, instanceLocationBox.Text.Trim() } :
                new[] { specificLocation };
            int previous = profiles.Count;
            foreach (var location in directories)
            {
                if (String.IsNullOrWhiteSpace(location) || !Directory.Exists(location)) continue;
                foreach (var instance in Directory.GetDirectories(location))
                {
                    try
                    {
                        var marker = Path.Combine(instance, ".zlauncher-instance");
                        var root = Path.Combine(instance, ".minecraft");
                        var game = Path.Combine(instance, "game");
                        var versions = Path.Combine(root, "versions");
                        if (!File.Exists(marker) || !Directory.Exists(game) || !Directory.Exists(versions)) continue;
                        var markerText = File.ReadAllText(marker, Encoding.UTF8).Trim();
                        string version = null;
                        var metadata = Path.Combine(instance, ".zlauncher-profile.json");
                        string name = null;
                        GameProfile metadataProfile = null;
                        if (File.Exists(metadata))
                        {
                            metadataProfile = json.Deserialize<GameProfile>(File.ReadAllText(metadata, Encoding.UTF8));
                            if (metadataProfile != null)
                            { version = metadataProfile.version; name = metadataProfile.name; }
                        }
                        if (String.IsNullOrEmpty(version) && markerText != "mrpack") version = markerText;
                        if (String.IsNullOrEmpty(version) || !File.Exists(Path.Combine(versions, version, version + ".json")))
                        {
                            version = null;
                            foreach (var folder in Directory.GetDirectories(versions))
                            {
                                var candidate = Path.GetFileName(folder);
                                if (!File.Exists(Path.Combine(folder, candidate + ".json"))) continue;
                                if (version == null) version = candidate;
                                if (candidate.StartsWith("fabric-loader-", StringComparison.OrdinalIgnoreCase) ||
                                    candidate.StartsWith("quilt-loader-", StringComparison.OrdinalIgnoreCase) ||
                                    candidate.StartsWith("neoforge-", StringComparison.OrdinalIgnoreCase) ||
                                    candidate.IndexOf("-forge-", StringComparison.OrdinalIgnoreCase) >= 0)
                                { version = candidate; break; }
                            }
                        }
                        if (String.IsNullOrEmpty(version)) continue;
                        AddProfile(new GameProfile { name = String.IsNullOrWhiteSpace(name) ?
                            "恢复的实例 · " + version : name, root = root, gameDir = game,
                            version = version, source = markerText == "mrpack" ? "Modrinth 整合包" : "游戏 ZIP",
                            memoryMode = metadataProfile == null ? null : metadataProfile.memoryMode,
                            memoryMb = metadataProfile == null ? null : metadataProfile.memoryMb,
                            customResolution = metadataProfile == null ? null : metadataProfile.customResolution,
                            width = metadataProfile == null ? null : metadataProfile.width,
                            height = metadataProfile == null ? null : metadataProfile.height });
                    }
                    catch { /* A damaged instance is skipped without blocking the launcher. */ }
                }
            }
            if (profiles.Count != previous) { RefreshProfiles(); SaveProfiles(); }
        }

        private void SaveProfiles()
        {
            try
            {
                var stored = new List<GameProfile>();
                foreach (var profile in profiles)
                    stored.Add(new GameProfile { name = profile.name, version = profile.version, source = profile.source,
                        root = PortablePath(profile.root), gameDir = PortablePath(profile.gameDir),
                        memoryMode = profile.memoryMode, memoryMb = profile.memoryMb,
                        customResolution = profile.customResolution, width = profile.width, height = profile.height });
                File.WriteAllText(Path.Combine(home, "profiles.json"), json.Serialize(stored), new UTF8Encoding(false));
            }
            catch (Exception error) { MessageBox.Show(this, "游戏列表无法保存：" + error.Message, "提示"); }
        }

        private string ResolveStoredPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)) return path;
            return Path.GetFullPath(Path.Combine(home, path));
        }

        private string PortablePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return path;
            var full = Path.GetFullPath(path);
            var prefix = Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? "." + Path.DirectorySeparatorChar + full.Substring(prefix.Length) : full;
        }

        private void AddProfile(GameProfile incoming)
        {
            if (hiddenProfileKeys.Contains(HiddenProfileKey(incoming))) return;
            foreach (var existing in profiles)
            {
                if (String.Equals(existing.root, incoming.root, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(existing.version, incoming.version, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(existing.gameDir ?? "", incoming.gameDir ?? "", StringComparison.OrdinalIgnoreCase)) return;
            }
            profiles.Add(incoming);
        }

        private void RefreshProfiles()
        {
            profileList.BeginUpdate();
            try
            {
                profileList.Items.Clear();
                var term = profileSearch.Text.Trim();
                foreach (var profile in profiles)
                {
                    var position = String.IsNullOrEmpty(profile.gameDir) ? profile.root : profile.gameDir;
                    if (term.Length > 0 &&
                        (profile.name ?? "").IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                        (profile.version ?? "").IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                        position.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    var row = new ListViewItem(new[] { profile.name ?? profile.version, profile.version,
                        position, Localization.T(profile.source ?? "本地扫描") });
                    row.Tag = profile;
                    profileList.Items.Add(row);
                }
            }
            finally { profileList.EndUpdate(); }
            RefreshGamePicker();
        }

        private void UpdateGamePickerText()
        {
            gamePicker.Text = selectedProfile == null ? "选择已安装的游戏实例" :
                (selectedProfile.name ?? selectedProfile.version) + "  ·  " + selectedProfile.version;
            gamePickerHint.Text = selectedProfile == null ?
                "尚未选择实例，可在右侧扫描本地游戏。" :
                "当前版本  " + selectedProfile.version + "   ·   " + (selectedProfile.source ?? "本地游戏");
            instanceSettingsButton.Enabled = selectedProfile != null;
            instanceSettingsButton.Text = selectedProfile == null ? "设置当前实例的内存与分辨率…" :
                "实例设置  ·  内存：" + (String.IsNullOrEmpty(selectedProfile.memoryMode) ? "全局" : "单独") +
                "  /  分辨率：" + (selectedProfile.customResolution.HasValue ? "单独" : "全局");
        }

        private void SaveInstanceMetadata(GameProfile profile)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(profile.root));
            if (parent == null || !Path.GetFileName(profile.root).Equals(".minecraft", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(parent, ".zlauncher-instance"))) return;
            var path = Path.Combine(parent, ".zlauncher-profile.json");
            var data = File.Exists(path) ?
                json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8)) :
                new Dictionary<string, object>();
            if (data == null) data = new Dictionary<string, object>();
            data["name"] = profile.name;
            data["version"] = profile.version;
            data["memoryMode"] = profile.memoryMode;
            data["memoryMb"] = profile.memoryMb;
            data["customResolution"] = profile.customResolution;
            data["width"] = profile.width;
            data["height"] = profile.height;
            File.WriteAllText(path, json.Serialize(data), new UTF8Encoding(false));
        }

        private void EditInstanceLaunchSettings()
        {
            var profile = selectedProfile;
            if (profile == null) return;
            using (var dialog = new Form())
            {
                dialog.Text = "实例设置 · " + (profile.name ?? profile.version);
                dialog.ClientSize = new Size(560, 465);
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Font = Font;
                dialog.BackColor = Color.White;
                var title = Label("此实例的启动设置", 22, 18, 500);
                title.Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold);
                title.ForeColor = Accent;
                dialog.Controls.Add(title);
                var note = Label("未单独设置的项目会跟随全局默认值。", 22, 51, 510);
                note.ForeColor = Color.DimGray;
                dialog.Controls.Add(note);

                var memoryGroup = new GroupBox { Text = "内存分配", Location = new Point(22, 79),
                    Size = new Size(516, 145) };
                dialog.Controls.Add(memoryGroup);
                var memoryOverride = new CheckBox { Text = "此实例单独设置内存", Location = new Point(16, 26),
                    Size = new Size(245, 26), Checked = !String.IsNullOrEmpty(profile.memoryMode) };
                memoryGroup.Controls.Add(memoryOverride);
                var memoryAuto = new RadioButton { Text = "自动分配（每次启动时计算）", Location = new Point(35, 60),
                    Size = new Size(260, 25), Checked = profile.memoryMode == "auto" ||
                    (String.IsNullOrEmpty(profile.memoryMode) && automaticMemory.Checked) };
                memoryGroup.Controls.Add(memoryAuto);
                var memoryCustom = new RadioButton { Text = "自定义", Location = new Point(35, 96),
                    Size = new Size(100, 25), Checked = profile.memoryMode == "custom" ||
                    (String.IsNullOrEmpty(profile.memoryMode) && customMemory.Checked) };
                memoryGroup.Controls.Add(memoryCustom);
                var memoryValue = new NumericUpDown { Location = new Point(150, 96), Size = new Size(125, 27),
                    Minimum = 1024, Maximum = 65536, Increment = 256,
                    Value = Math.Max(1024, Math.Min(65536, profile.memoryMb ?? (int)memoryMbBox.Value)) };
                memoryGroup.Controls.Add(memoryValue);
                memoryGroup.Controls.Add(new Label { Text = "MB", Location = new Point(284, 100), Size = new Size(45, 24) });
                Action refreshMemory = delegate
                {
                    memoryAuto.Enabled = memoryCustom.Enabled = memoryOverride.Checked;
                    memoryValue.Enabled = memoryOverride.Checked && memoryCustom.Checked;
                };
                memoryOverride.CheckedChanged += delegate { refreshMemory(); };
                memoryCustom.CheckedChanged += delegate { refreshMemory(); };
                refreshMemory();

                var resolutionGroup = new GroupBox { Text = "启动分辨率", Location = new Point(22, 235),
                    Size = new Size(516, 151) };
                dialog.Controls.Add(resolutionGroup);
                var resolutionOverride = new CheckBox { Text = "此实例单独设置分辨率", Location = new Point(16, 26),
                    Size = new Size(245, 26), Checked = profile.customResolution.HasValue };
                resolutionGroup.Controls.Add(resolutionOverride);
                var resolutionDefault = new RadioButton { Text = "由游戏决定", Location = new Point(35, 61),
                    Size = new Size(150, 25), Checked = profile.customResolution == false ||
                    (!profile.customResolution.HasValue && !customResolution.Checked) };
                resolutionGroup.Controls.Add(resolutionDefault);
                var resolutionCustom = new RadioButton { Text = "自定义", Location = new Point(35, 101),
                    Size = new Size(92, 25), Checked = profile.customResolution == true ||
                    (!profile.customResolution.HasValue && customResolution.Checked) };
                resolutionGroup.Controls.Add(resolutionCustom);
                var instanceWidth = new NumericUpDown { Location = new Point(139, 101), Size = new Size(100, 27),
                    Minimum = 640, Maximum = 7680,
                    Value = Math.Max(640, Math.Min(7680, profile.width ?? (int)widthBox.Value)) };
                resolutionGroup.Controls.Add(instanceWidth);
                resolutionGroup.Controls.Add(new Label { Text = "×", Location = new Point(250, 103), Size = new Size(24, 24) });
                var instanceHeight = new NumericUpDown { Location = new Point(285, 101), Size = new Size(100, 27),
                    Minimum = 480, Maximum = 4320,
                    Value = Math.Max(480, Math.Min(4320, profile.height ?? (int)heightBox.Value)) };
                resolutionGroup.Controls.Add(instanceHeight);
                Action refreshResolution = delegate
                {
                    resolutionDefault.Enabled = resolutionCustom.Enabled = resolutionOverride.Checked;
                    instanceWidth.Enabled = instanceHeight.Enabled = resolutionOverride.Checked && resolutionCustom.Checked;
                };
                resolutionOverride.CheckedChanged += delegate { refreshResolution(); };
                resolutionCustom.CheckedChanged += delegate { refreshResolution(); };
                refreshResolution();

                var reset = Button("全部跟随全局", 22, 409, 150);
                reset.Click += delegate { memoryOverride.Checked = false; resolutionOverride.Checked = false; };
                dialog.Controls.Add(reset);
                var cancel = Button("取消", 354, 409, 85);
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.Add(cancel);
                var save = Button("保存", 453, 409, 85);
                StylePrimary(save);
                save.DialogResult = DialogResult.OK;
                dialog.Controls.Add(save);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                profile.memoryMode = memoryOverride.Checked ? (memoryCustom.Checked ? "custom" : "auto") : null;
                profile.memoryMb = memoryOverride.Checked && memoryCustom.Checked ? (int?)memoryValue.Value : null;
                profile.customResolution = resolutionOverride.Checked ? (bool?)resolutionCustom.Checked : null;
                profile.width = resolutionOverride.Checked && resolutionCustom.Checked ? (int?)instanceWidth.Value : null;
                profile.height = resolutionOverride.Checked && resolutionCustom.Checked ? (int?)instanceHeight.Value : null;
                SaveProfiles();
                try { SaveInstanceMetadata(profile); }
                catch (Exception error) { MessageBox.Show(this, "实例设置已保存到游戏列表，但实例备份写入失败：" + error.Message,
                    "保存提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                UpdateGamePickerText();
            }
        }

        private void ToggleGamePicker()
        {
            if (gamePickerList.Visible) { gamePickerList.Visible = false; return; }
            gamePickerList.Visible = true;
            RefreshGamePicker();
            gamePickerList.BringToFront();
        }

        private void RefreshGamePicker()
        {
            if (gamePickerList == null) return;
            if (!gamePickerList.Visible) { UpdateGamePickerText(); return; }
            gamePickerList.SuspendLayout();
            gamePickerList.AutoScroll = false;
            var oldRows = gamePickerList.Controls.Cast<Control>().ToArray();
            gamePickerList.Controls.Clear();
            foreach (var oldRow in oldRows) oldRow.Dispose();
            gamePickerList.Height = Math.Min(190, Math.Max(64, profiles.Count * 43 + 8));
            for (int index = 0; index < profiles.Count; index++)
            {
                var profile = profiles[index];
                int rowWidth = gamePickerList.ClientSize.Width - (profiles.Count > 4 ? 18 : 2);
                var row = new Panel { Location = new Point(0, index * 43), Size = new Size(rowWidth, 43), BackColor =
                    Object.ReferenceEquals(profile, selectedProfile) ? Color.FromArgb(224, 240, 255) : Color.White };
                var choice = new RoundedButton { Text = (profile.name ?? profile.version) + "  ·  " + profile.version +
                    "    [" + (profile.source ?? "本地") + "]", Location = new Point(4, 3), Size = new Size(rowWidth - 48, 36),
                    TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = row.BackColor };
                choice.AutoEllipsis = true;
                choice.FlatAppearance.BorderSize = 0;
                choice.Click += delegate { gamePickerList.Visible = false; SelectProfile(profile); };
                row.Controls.Add(choice);
                var delete = new RoundedButton { Text = "", ShowCloseIcon = true,
                    Location = new Point(rowWidth - 39, 4), Size = new Size(34, 34),
                    FlatStyle = FlatStyle.Flat, BackColor = row.BackColor, ForeColor = Color.Firebrick };
                delete.FlatAppearance.BorderSize = 0;
                delete.AccessibleName = "删除游戏实例";
                delete.Click += delegate { DeleteProfile(profile); };
                row.Controls.Add(delete);
                gamePickerList.Controls.Add(row);
            }
            if (profiles.Count == 0)
                gamePickerList.Controls.Add(new Label { Text = "还没有游戏实例，请先扫描或导入。",
                    Location = new Point(12, 12), Size = new Size(gamePickerList.ClientSize.Width - 24, 30), ForeColor = Color.DimGray });
            gamePickerList.AutoScrollMinSize = new Size(0, profiles.Count * 43);
            gamePickerList.AutoScroll = profiles.Count > 4;
            gamePickerList.ResumeLayout();
            UpdateGamePickerText();
        }

        private void ScanLocalFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择包含 versions 的 .minecraft 根目录";
                if (Directory.Exists(GameRoot)) dialog.SelectedPath = GameRoot;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                rootBox.Text = dialog.SelectedPath;
                RevealHiddenProfilesForRoot(GameRoot);
                ScanVersions();
                if (versionBox.Items.Count == 0)
                    MessageBox.Show(this, "该目录没有找到可用的游戏版本。", "扫描结果");
            }
        }

        private bool SelectProfile()
        {
            if (profileList.SelectedItems.Count == 0) { MessageBox.Show(this, "请先在列表中选择一个游戏。"); return false; }
            var profile = profileList.SelectedItems[0].Tag as GameProfile;
            return SelectProfile(profile);
        }

        private bool SelectProfile(GameProfile profile)
        {
            if (profile == null || !Directory.Exists(profile.root) ||
                !File.Exists(Path.Combine(profile.root, "versions", profile.version, profile.version + ".json")) ||
                (!String.IsNullOrEmpty(profile.gameDir) && !Directory.Exists(profile.gameDir)))
            { MessageBox.Show(this, "这个游戏的位置已失效。请重新扫描或导入。"); return false; }
            loadingProfile = true;
            try
            {
                rootBox.Text = profile.root;
                ScanVersions();
                versionBox.SelectedItem = profile.version;
                activeGameDir = profile.gameDir;
                selectedProfile = profile;
            }
            finally { loadingProfile = false; }
            RefreshAllContent();
            RefreshGamePicker();
            RefreshMaintenance();
            SaveSettings();
            return true;
        }

        private void DeleteProfile(GameProfile profile)
        {
            if (profile == null || installingGamePackage) return;
            var root = Path.GetFullPath(profile.root);
            var parent = Path.GetDirectoryName(root);
            var managed = parent != null && Path.GetFileName(root).Equals(".minecraft", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(parent, ".zlauncher-instance")) &&
                (profile.source == "游戏 ZIP" || profile.source == "Modrinth 整合包" || profile.source == "复制实例");
            var imported = profile.source == "导入整合包" && !String.IsNullOrWhiteSpace(profile.gameDir) &&
                Path.GetFileName(profile.gameDir).StartsWith("pack-", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFullPath(profile.gameDir).StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar + "launcher-instances" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            var sharedTarget = profiles.Any(other => !Object.ReferenceEquals(other, profile) &&
                (managed ? String.Equals(other.root, root, StringComparison.OrdinalIgnoreCase) :
                 imported && String.Equals(other.gameDir, profile.gameDir, StringComparison.OrdinalIgnoreCase)));
            var canDeleteFiles = (managed || imported) && !sharedTarget && activeLaunches.Count == 0;
            DialogResult choice;
            using (var confirm = new Form())
            {
                confirm.Text = "删除游戏实例 · 请选择处理方式";
                confirm.ClientSize = new Size(540, 205);
                confirm.FormBorderStyle = FormBorderStyle.FixedDialog;
                confirm.ControlBox = false;
                confirm.ShowInTaskbar = false;
                confirm.StartPosition = FormStartPosition.CenterParent;
                confirm.Font = Font;
                var explanation = !managed && !imported ?
                    "这是外部扫描目录，为避免误删共用文件，只能从游戏列表移除。" :
                    sharedTarget ? "有其他游戏记录共用这些文件，不能从此处删除本地文件。" :
                    activeLaunches.Count > 0 ? "游戏仍在运行，请关闭游戏后再删除本地文件。" :
                    "删除文件会一并删除该实例的模组、配置和存档，无法撤销。";
                var message = new Label { Text = "是否删除本地文件？\n游戏实例：" +
                    (profile.name ?? profile.version) + "\n" + explanation,
                    Location = new Point(22, 20), Size = new Size(496, 96), AutoEllipsis = true };
                confirm.Controls.Add(message);
                bool decided = false;
                confirm.FormClosing += delegate(object sender, FormClosingEventArgs args) { if (!decided) args.Cancel = true; };
                var deleteFiles = Button("删除本地文件", 22, 142, 150);
                deleteFiles.Size = new Size(150, 43);
                deleteFiles.ForeColor = Color.Firebrick;
                deleteFiles.Enabled = canDeleteFiles;
                deleteFiles.Click += delegate { decided = true; confirm.DialogResult = DialogResult.Yes; confirm.Close(); };
                confirm.Controls.Add(deleteFiles);
                var removeRecord = Button("仅删除游戏列表", 184, 142, 180);
                removeRecord.Size = new Size(180, 43);
                removeRecord.Click += delegate { decided = true; confirm.DialogResult = DialogResult.No; confirm.Close(); };
                confirm.Controls.Add(removeRecord);
                var cancel = Button("取消", 376, 142, 142);
                cancel.Size = new Size(142, 43);
                cancel.Click += delegate { decided = true; confirm.DialogResult = DialogResult.Cancel; confirm.Close(); };
                confirm.Controls.Add(cancel);
                choice = confirm.ShowDialog(this);
            }
            if (choice == DialogResult.Cancel) return;
            if (choice == DialogResult.No) { RemoveProfileRecord(profile, true); return; }
            if (choice != DialogResult.Yes || !canDeleteFiles) return;
            try
            {
                if (managed) Directory.Delete(parent, true);
                else if (imported) Directory.Delete(profile.gameDir, true);
                if (hiddenProfileKeys.Remove(HiddenProfileKey(profile))) SaveHiddenProfiles();
                RemoveProfileRecord(profile, false);
            }
            catch (Exception error) { MessageBox.Show(this, "删除失败：" + error.Message, "删除游戏实例"); }
        }

        private void RemoveProfileRecord(GameProfile profile, bool hideFromAutomaticScan)
        {
            if (hideFromAutomaticScan)
            {
                hiddenProfileKeys.Add(HiddenProfileKey(profile));
                SaveHiddenProfiles();
            }
            profiles.Remove(profile);
            if (Object.ReferenceEquals(selectedProfile, profile))
            {
                selectedProfile = null;
                activeGameDir = null;
                rootBox.Text = "";
                versionBox.Items.Clear();
                UpdateJavaLabel();
            }
            gamePickerList.Visible = false;
            RefreshProfiles();
            RefreshAllContent();
            RefreshMaintenance();
            SaveProfiles();
            SaveSettings();
        }

        private void RemoveProfile()
        {
            if (profileList.SelectedItems.Count == 0) return;
            var profile = profileList.SelectedItems[0].Tag as GameProfile;
            if (profile == null) return;
            var answer = MessageBox.Show(this, "只从列表移除“" + profile.name + "”的快捷记录；不会删除游戏文件。继续吗？",
                "移除记录", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            RemoveProfileRecord(profile, true);
        }

        private async Task ImportPack()
        {
            if (installingGamePackage) return;
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "选择本地 ZIP 或 Modrinth .mrpack 整合包";
                dialog.Filter = "整合包 (*.zip;*.mrpack)|*.zip;*.mrpack|ZIP 整合包 (*.zip)|*.zip|Modrinth 整合包 (*.mrpack)|*.mrpack";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                bool isMrpack;
                bool isManifest;
                try
                {
                    using (var archive = ZipFile.OpenRead(dialog.FileName))
                    {
                        isMrpack = archive.GetEntry("modrinth.index.json") != null;
                        isManifest = archive.Entries.Any(entry =>
                            entry.FullName.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) ||
                            entry.FullName.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase));
                    }
                }
                catch (Exception error) { MessageBox.Show(this, "无法读取整合包：" + error.Message); return; }
                if (!isMrpack && String.Equals(Path.GetExtension(dialog.FileName), ".mrpack", StringComparison.OrdinalIgnoreCase))
                { MessageBox.Show(this, "这个 .mrpack 缺少 modrinth.index.json。", "导入整合包"); return; }
                GamePackageInfo fullGame = null;
                if (!isMrpack)
                {
                    fullGame = GamePackageInstaller.Inspect(dialog.FileName);
                    if (!fullGame.IsValid)
                    {
                        if (!isManifest)
                        { MessageBox.Show(this, "无法识别为完整游戏 ZIP：" + fullGame.Error, "导入整合包"); return; }
                        fullGame = null;
                    }
                }
                string destination;
                using (var locationDialog = new FolderBrowserDialog())
                {
                    locationDialog.Description = "选择整合包实例的保存位置；启动器会在所选文件夹内创建新的独立实例子目录";
                    locationDialog.ShowNewFolderButton = true;
                    var preferred = instanceLocationBox.Text.Trim();
                    locationDialog.SelectedPath = Directory.Exists(preferred) ? preferred :
                        Directory.Exists(DefaultInstancesDirectory) ? DefaultInstancesDirectory : home;
                    if (locationDialog.ShowDialog(this) != DialogResult.OK) return;
                    destination = locationDialog.SelectedPath;
                }
                try
                {
                    if (!Path.IsPathRooted(destination)) throw new InvalidDataException("请选择完整的实例保存路径。");
                    destination = Path.GetFullPath(destination);
                    if (!Directory.Exists(destination)) throw new DirectoryNotFoundException("所选的实例保存位置不存在。");
                    instanceLocationBox.Text = destination;
                }
                catch (Exception error) { MessageBox.Show(this, "实例保存位置无效：" + error.Message); return; }
                UseWaitCursor = true;
                BeginOperation();
                importPackButton.Enabled = false;
                try
                {
                    importStatus.Text = fullGame == null ? "正在安装整合包及所需游戏版本，请勿关闭启动器……" :
                        "正在解压完整游戏并创建实例……";
                    GameProfile imported;
                    if (fullGame != null)
                    {
                        var parentVersions = new HashSet<string>(fullGame.VersionParents.Values.Where(x => !String.IsNullOrEmpty(x)),
                            StringComparer.OrdinalIgnoreCase);
                        var importVersion = fullGame.Versions.FirstOrDefault(x => !parentVersions.Contains(x)) ?? fullGame.Versions[0];
                        var token = operationToken.Token;
                        var installed = await Task.Run(() => GamePackageInstaller.Install(
                            dialog.FileName, importVersion, destination, null, token));
                        imported = new GameProfile { name = Path.GetFileNameWithoutExtension(dialog.FileName),
                            root = installed.Root, version = installed.Version,
                            gameDir = installed.GameDirectory, source = "游戏 ZIP" };
                    }
                    else imported = await InstallPackProcess(dialog.FileName, destination);
                    AddProfile(imported);
                    RefreshProfiles();
                    SaveProfiles();
                    SaveSettings();
                    SelectProfile(imported);
                    importStatus.Text = "导入完成：" + imported.name;
                    MessageBox.Show(this, "导入完成：" + imported.name + "\n游戏实例：" + imported.gameDir +
                        "\n已自动选中，可以直接启动。", "导入整合包");
                }
                catch (OperationCanceledException)
                {
                    importStatus.Text = "已取消导入；已下载部分可在下次重试时续传。";
                }
                catch (Exception error)
                {
                    int before = profiles.Count;
                    RecoverManagedProfiles();
                    var recovered = profiles.Count > before ? "\n已找回一个完成安装但未加入列表的实例，请检查顶部游戏列表。" : "";
                    importStatus.Text = "导入失败：" + error.Message;
                    MessageBox.Show(this, "导入失败：" + error.Message + recovered, "导入整合包");
                }
                finally { UseWaitCursor = false; EndOperation(); importPackButton.Enabled = true; }
            }
        }

        private string RunLoaderHelper(Action<string> progress, params string[] arguments)
        {
            var python = Path.Combine(home, "python", "python.exe");
            var script = Path.Combine(home, "install_loader.py");
            if (!File.Exists(python) || !File.Exists(script))
                throw new FileNotFoundException("内置加载器安装组件缺失，请重新解压完整启动器。", script);
            var command = new StringBuilder();
            command.Append('"').Append(script).Append('"');
            foreach (var argument in arguments)
            {
                // Windows paths cannot contain quotes; reject them to keep ProcessStartInfo arguments unambiguous.
                if (argument == null || argument.IndexOf('"') >= 0)
                    throw new InvalidDataException("安装参数无效。");
                command.Append(" \"").Append(argument.EndsWith("\\", StringComparison.Ordinal) ? argument + "." : argument).Append('"');
            }
            var start = new ProcessStartInfo(python, command.ToString())
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            string result = null;
            string error = null;
            using (var process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                {
                    var line = eventArgs.Data;
                    if (String.IsNullOrEmpty(line)) return;
                    if (line.StartsWith("RESULT\t", StringComparison.Ordinal)) result = line.Substring(7);
                    else if (line.StartsWith("ERROR\t", StringComparison.Ordinal)) error = line.Substring(6);
                    else if (progress != null) progress(line);
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                { if (!String.IsNullOrWhiteSpace(eventArgs.Data) && String.IsNullOrWhiteSpace(error)) error = eventArgs.Data; };
                if (installingGamePackage) CheckOperationCancelled();
                process.Start();
                if (installingGamePackage) { activeInstallerProcess = process; if (operationCancelled) try { process.Kill(); } catch { } }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                int timeout = arguments.Length > 0 && arguments[0] == "list" ? 90000 : 900000;
                if (!process.WaitForExit(timeout))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new TimeoutException("加载器操作超时，请检查官方站点或代理连接后重试。");
                }
                process.WaitForExit();
                if (installingGamePackage) { activeInstallerProcess = null; if (operationCancelled && process.ExitCode != 0) CheckOperationCancelled(); }
                if (process.ExitCode != 0) throw new InvalidDataException(error ?? "加载器安装进程失败。");
            }
            if (String.IsNullOrWhiteSpace(result)) throw new InvalidDataException("加载器安装进程没有返回结果。");
            return result;
        }

        private string RunOfficialHelper(Action<string> progress, params string[] arguments)
        { return RunOfficialHelperCore(false,progress,arguments); }

        private string RunOfficialHelperCore(bool background,Action<string> progress, params string[] arguments)
        {
            var python = Path.Combine(home, "python", "python.exe");
            var script = Path.Combine(home, "install_official.py");
            if (!File.Exists(python) || !File.Exists(script))
                throw new FileNotFoundException("内置官方游戏下载组件缺失，请重新解压完整启动器。", script);
            var command = new StringBuilder();
            command.Append('"').Append(script).Append('"');
            foreach (var argument in arguments)
            {
                if (argument == null || argument.IndexOf('"') >= 0)
                    throw new InvalidDataException("下载参数无效。");
                command.Append(" \"").Append(argument.EndsWith("\\", StringComparison.Ordinal) ? argument + "." : argument).Append('"');
            }
            var start = new ProcessStartInfo(python, command.ToString())
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            string result = null;
            string error = null;
            using (var process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                {
                    var line = eventArgs.Data;
                    if (String.IsNullOrEmpty(line)) return;
                    if (line.StartsWith("RESULT\t", StringComparison.Ordinal)) result = line.Substring(7);
                    else if (line.StartsWith("ERROR\t", StringComparison.Ordinal)) error = line.Substring(6);
                    else if (progress != null)
                    {
                        var tab = line.IndexOf('\t');
                        progress(tab >= 0 ? line.Substring(tab + 1) : line);
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                { if (!String.IsNullOrWhiteSpace(eventArgs.Data) && String.IsNullOrWhiteSpace(error)) error = eventArgs.Data; };
                if (!background && installingGamePackage) CheckOperationCancelled();
                process.Start();
                if(background) { bgProcess=process; if(bgCancel) try{process.Kill();}catch{} }
                if (!background && installingGamePackage) { activeInstallerProcess = process; if (operationCancelled) try { process.Kill(); } catch { } }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                int timeout = arguments.Length > 0 && arguments[0] == "list" ? 90000 : 3600000;
                if (!process.WaitForExit(timeout))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new TimeoutException("官方下载超时，请检查网络连接后重试。");
                }
                process.WaitForExit();
                if (!background && installingGamePackage) { activeInstallerProcess = null; if (operationCancelled && process.ExitCode != 0) CheckOperationCancelled(); }
                if (process.ExitCode != 0) throw new InvalidDataException(error ?? "官方下载安装进程失败。");
            }
            if (String.IsNullOrWhiteSpace(result)) throw new InvalidDataException("官方下载安装进程没有返回结果。");
            return result;
        }

        private string InstallLoaderProcess(string root, string game, string baseVersion, string loader, string loaderVersion,
            string apiVersion, Action<string> progress = null)
        {
            var raw = RunLoaderHelper(line =>
            {
                if (progress != null) progress(line);
                if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => packageStatus.Text = line.Length > 115 ? line.Substring(0, 115) + "…" : line));
            },
                "install", root, game, baseVersion, loader, loaderVersion, apiVersion);
            var installed = json.Deserialize<LoaderInstallResult>(raw);
            if (installed == null || String.IsNullOrWhiteSpace(installed.version))
                throw new InvalidDataException("加载器安装结果不完整。");
            return installed.version;
        }

        private async Task<GameProfile> InstallPackProcess(string archivePath, string destination)
        {
            var python = Path.Combine(home, "python", "python.exe");
            var installer = Path.Combine(home, "install_pack.py");
            if (!File.Exists(python) || !File.Exists(installer))
                throw new FileNotFoundException("内置的整合包导入组件缺失；请重新解压完整启动器。", installer);
            string result = null;
            string lastError = null;
            // A quoted Windows argument ending in '\' can consume its closing
            // quote. Appending "." also keeps drive roots such as D:\ intact.
            var destinationArgument = Path.Combine(destination, ".");
            var rootArgument = ".";
            var info = new ProcessStartInfo(python, "\"" + installer + "\" \"" + archivePath + "\" \"" +
                destinationArgument + "\" \"" + rootArgument + "\" \"\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            await Task.Run(() =>
            {
                using (var process = new Process { StartInfo = info })
                {
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                    {
                        var line = eventArgs.Data;
                        if (String.IsNullOrWhiteSpace(line)) return;
                        if (line.StartsWith("RESULT\t", StringComparison.Ordinal)) result = line.Substring(7);
                        else if (line.StartsWith("ERROR\t", StringComparison.Ordinal)) lastError = line.Substring(6);
                        else if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => importStatus.Text = line.Length > 115 ? line.Substring(0, 115) + "…" : line));
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs eventArgs)
                    { if (!String.IsNullOrWhiteSpace(eventArgs.Data) && String.IsNullOrWhiteSpace(lastError)) lastError = eventArgs.Data; };
                    CheckOperationCancelled();
                    process.Start();
                    activeInstallerProcess = process;
                    if (operationCancelled) try { process.Kill(); } catch { }
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(3600000))
                    {
                        process.Kill();
                        process.WaitForExit();
                        throw new TimeoutException("整合包导入超过 1 小时。已保留下载缓存，可检查网络后重试。");
                    }
                    process.WaitForExit();
                    activeInstallerProcess = null;
                    if (operationCancelled && process.ExitCode != 0) CheckOperationCancelled();
                    if (process.ExitCode != 0) throw new InvalidDataException(lastError ?? "在线整合包安装进程失败。");
                }
            });
            if (String.IsNullOrWhiteSpace(result)) throw new InvalidDataException("安装进程没有返回实例信息。");
            var profile = json.Deserialize<GameProfile>(result);
            if (profile == null || !Directory.Exists(profile.root) || !Directory.Exists(profile.gameDir) ||
                !File.Exists(Path.Combine(profile.root, "versions", profile.version, profile.version + ".json")))
                throw new InvalidDataException("安装进程返回的游戏实例不完整。");
            return profile;
        }

        private GameProfile ExtractPack(string archivePath, string root, string version)
        {
            using (var archive = ZipFile.OpenRead(archivePath))
            {
                if (archive.Entries.Count > 20000) throw new InvalidDataException("ZIP 文件项过多。");
                var manifestEntry = archive.GetEntry("manifest.json");
                if (manifestEntry == null) throw new InvalidDataException("找不到 manifest.json；目前支持完整的 CurseForge/HMCL overrides 整合包。");
                Dictionary<string, object> manifest;
                using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                    manifest = json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                if (manifest == null || !manifest.ContainsKey("overrides") || !manifest.ContainsKey("minecraft"))
                    throw new InvalidDataException("整合包清单缺少 overrides 或 Minecraft 信息。");
                var files = manifest.ContainsKey("files") ? manifest["files"] as System.Collections.ICollection : null;
                if (files == null || files.Count != 0)
                    throw new InvalidDataException("该整合包还需要在线下载模组，离线导入不支持。请提供含全部模组文件的整合包。");
                var overrides = Convert.ToString(manifest["overrides"]);
                if (!System.Text.RegularExpressions.Regex.IsMatch(overrides, "^[A-Za-z0-9_-]+$"))
                    throw new InvalidDataException("overrides 文件夹名称不安全。");
                var minecraft = manifest["minecraft"] as Dictionary<string, object>;
                var packVersion = minecraft != null && minecraft.ContainsKey("version") ? Convert.ToString(minecraft["version"]) : "";
                var installedVersion = ReadClientVersion(root, version);
                if (packVersion.Length > 0 && installedVersion.Length > 0 &&
                    !String.Equals(packVersion, installedVersion, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("整合包需要 Minecraft " + packVersion + "，当前安装版本是 " + installedVersion + "。");
                var selectedJson = File.ReadAllText(Path.Combine(root, "versions", version, version + ".json"), Encoding.UTF8);
                var modLoaders = minecraft != null && minecraft.ContainsKey("modLoaders") ? minecraft["modLoaders"] as System.Collections.IEnumerable : null;
                if (modLoaders != null)
                    foreach (var loaderObject in modLoaders)
                    {
                        var loader = loaderObject as Dictionary<string, object>;
                        if (loader == null || !loader.ContainsKey("id")) continue;
                        var loaderId = Convert.ToString(loader["id"]);
                        if (loaderId.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase) &&
                            selectedJson.IndexOf("net.fabricmc:fabric-loader:" + loaderId.Substring(7), StringComparison.OrdinalIgnoreCase) < 0)
                            throw new InvalidDataException("整合包需要 " + loaderId + "；当前选中的游戏版本未检测到对应 Fabric Loader。");
                    }

                var name = manifest.ContainsKey("name") ? Convert.ToString(manifest["name"]) : Path.GetFileNameWithoutExtension(archivePath);
                var packRelease = manifest.ContainsKey("version") ? Convert.ToString(manifest["version"]) : "";
                var baseDir = Path.Combine(root, "launcher-instances");
                Directory.CreateDirectory(baseDir);
                var id = Guid.NewGuid().ToString("N").Substring(0, 12);
                var target = Path.Combine(baseDir, "pack-" + id);
                var temporary = Path.Combine(baseDir, ".import-" + id);
                Directory.CreateDirectory(temporary);
                try
                {
                    long total = 0;
                    int copied = 0;
                    var prefix = overrides + "/";
                    var safeRoot = Path.GetFullPath(temporary).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    foreach (var entry in archive.Entries)
                    {
                        var entryName = entry.FullName;
                        if (!entryName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        var relative = entryName.Substring(prefix.Length);
                        if (relative.Length == 0) continue;
                        if (relative.Contains("\\") || relative.Contains(":") || relative.StartsWith("/") ||
                            relative.Split('/').Length > 30 || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                            throw new InvalidDataException("整合包包含不安全路径：" + entryName);
                        var output = Path.GetFullPath(Path.Combine(temporary, relative.Replace('/', Path.DirectorySeparatorChar)));
                        if (!output.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("整合包路径越界：" + entryName);
                        total += entry.Length;
                        if (total > 8L * 1024 * 1024 * 1024) throw new InvalidDataException("解压后超过 8 GB 安全上限。");
                        if (entryName.EndsWith("/")) { Directory.CreateDirectory(output); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(output));
                        using (var input = entry.Open())
                        using (var outputStream = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                            input.CopyTo(outputStream);
                        copied++;
                    }
                    if (copied == 0) throw new InvalidDataException("整合包的 overrides 文件夹为空。");
                    Directory.Move(temporary, target);
                }
                catch
                {
                    if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
                    throw;
                }
                return new GameProfile { name = name + (packRelease.Length == 0 ? "" : " · " + packRelease),
                    root = root, version = version, gameDir = target, source = "导入整合包" };
            }
        }

        private string ReadClientVersion(string root, string version)
        {
            try
            {
                var path = Path.Combine(root, "versions", version, version + ".json");
                var data = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                if (data.ContainsKey("clientVersion")) return Convert.ToString(data["clientVersion"]);
                if (data.ContainsKey("inheritsFrom")) return Convert.ToString(data["inheritsFrom"]);
                var match = System.Text.RegularExpressions.Regex.Match(version, @"(?<!\d)\d+\.\d+(?:\.\d+)?(?!\d)");
                return match.Success ? match.Value : "";
            }
            catch { return ""; }
        }

        private string GameRoot { get { return rootBox.Text.Trim(); } }
        private string SelectedVersion { get { return versionBox.SelectedItem == null ? "" : versionBox.SelectedItem.ToString(); } }

        private string GameDirectory()
        {
            var root = GameRoot;
            var version = SelectedVersion;
            if (!Directory.Exists(root) || version.Length == 0 ||
                !File.Exists(Path.Combine(root, "versions", version, version + ".json"))) return null;
            if (!String.IsNullOrEmpty(activeGameDir))
                return Directory.Exists(activeGameDir) ? activeGameDir : null;
            if (version.Length > 0)
            {
                var isolated = Path.Combine(root, "versions", version);
                if (Directory.Exists(Path.Combine(isolated, "mods")) || Directory.Exists(Path.Combine(isolated, "saves"))) return isolated;
            }
            return root;
        }

        private void ScanVersions()
        {
            var old = SelectedVersion.Length > 0 ? SelectedVersion : (saved.version ?? "");
            versionBox.Items.Clear();
            var versions = Path.Combine(GameRoot, "versions");
            if (!Directory.Exists(versions)) { javaLabel.Text = "找不到 versions 文件夹，请选择完整的 .minecraft 根目录。"; return; }
            foreach (var dir in Directory.GetDirectories(versions))
            {
                var name = Path.GetFileName(dir);
                if (File.Exists(Path.Combine(dir, name + ".json"))) versionBox.Items.Add(name);
            }
            if (versionBox.Items.Count == 0) { javaLabel.Text = "没有找到已安装的游戏版本。"; return; }
            int index = versionBox.Items.IndexOf(old);
            versionBox.SelectedIndex = index < 0 ? 0 : index;
            UpdateJavaLabel();
            var parent = Path.GetDirectoryName(Path.GetFullPath(GameRoot));
            var managedMarker = parent == null ? "" : Path.Combine(parent, ".zlauncher-instance");
            var managedProfile = profiles.Exists(profile => profile.source == "游戏 ZIP" &&
                String.Equals(profile.root, GameRoot, StringComparison.OrdinalIgnoreCase));
            if (!managedProfile && !File.Exists(managedMarker))
                foreach (string version in versionBox.Items)
                    AddProfile(new GameProfile { name = version, root = GameRoot, version = version, source = "本地扫描" });
            RefreshProfiles();
            if (!loadingProfile)
            {
                var scanned = profiles.Find(profile => profile.source == "本地扫描" &&
                    String.Equals(profile.root, GameRoot, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(profile.version, SelectedVersion, StringComparison.OrdinalIgnoreCase));
                if (scanned != null) { selectedProfile = scanned; RefreshGamePicker(); }
            }
            SaveProfiles();
        }

        private void UpdateJavaLabel()
        {
            javaLabel.Text = SelectedVersion.Length == 0 ? "请先选择游戏版本。" :
                "已选择 " + SelectedVersion + "；启动时会按版本元数据检查 Java，缺少则自动下载部署。";
            UpdateMemoryDisplay();
        }

        private void UpdateMemoryMode()
        {
            bool manual = customMemory.Checked;
            memorySlider.Enabled = manual;
            memoryMbBox.Enabled = manual;
            UpdateMemoryDisplay();
        }

        private int CountSelectedMods()
        {
            var game = GameDirectory();
            var folder = game == null ? null : Path.Combine(game, "mods");
            if (folder == null || !Directory.Exists(folder)) return 0;
            try
            {
                var stamp = Directory.GetLastWriteTimeUtc(folder);
                if (String.Equals(cachedModPath, folder, StringComparison.OrdinalIgnoreCase) &&
                    cachedModStamp == stamp) return cachedModCount;
                cachedModPath = folder;
                cachedModStamp = stamp;
                cachedModCount = Directory.EnumerateFiles(folder, "*.jar", SearchOption.TopDirectoryOnly).Count();
                return cachedModCount;
            }
            catch { return 0; }
        }

        private int SelectedMemoryMb()
        {
            var mode = InstanceLaunchSettings.MemoryMode(selectedProfile,
                customMemory.Checked ? "custom" : "auto");
            if (mode == "custom")
                return InstanceLaunchSettings.ManualMemoryMb(selectedProfile, (int)memoryMbBox.Value);
            int total, available;
            return MemoryPlanner.TryRead(out total, out available) ?
                MemoryPlanner.SuggestMb(total, available, CountSelectedMods()) : 4096;
        }

        private bool SelectedCustomResolution()
        {
            return InstanceLaunchSettings.CustomResolution(selectedProfile, customResolution.Checked);
        }

        private int SelectedWidth()
        {
            return InstanceLaunchSettings.Width(selectedProfile, (int)widthBox.Value);
        }

        private int SelectedHeight()
        {
            return InstanceLaunchSettings.Height(selectedProfile, (int)heightBox.Value);
        }

        private void UpdateMemoryDisplay()
        {
            if (memoryGameValue.IsDisposed) return;
            int total, available;
            if (!MemoryPlanner.TryRead(out total, out available))
            {
                memoryUsedValue.Text = "系统内存信息不可用";
                memoryGameValue.Text = (customMemory.Checked ? (int)memoryMbBox.Value : 4096) + " MB · 全局预览";
                memoryGameValue.ForeColor = Ink;
                if (memoryBar.TotalMb != 0) { memoryBar.TotalMb = 0; memoryBar.Invalidate(); }
                return;
            }
            int maximum = MemoryPlanner.CustomMaximumMb(total);
            if (memoryMbBox.Maximum != maximum) memoryMbBox.Maximum = maximum;
            if (memorySlider.Maximum != maximum) memorySlider.Maximum = maximum;
            int allocation = automaticMemory.Checked ?
                MemoryPlanner.SuggestMb(total, available, CountSelectedMods()) : (int)memoryMbBox.Value;
            memoryUsedValue.Text = ((total - available) / 1024d).ToString("0.0") + " / " +
                (total / 1024d).ToString("0.0") + " GB";
            memoryGameValue.Text = allocation + " MB" +
                (allocation > Math.Max(0, available - 512) ? " · 可用不足" :
                 automaticMemory.Checked ? " · 自动" : " · 自定义");
            memoryGameValue.ForeColor = allocation > Math.Max(0, available - 512) ?
                Color.Firebrick : Ink;
            if (memoryBar.TotalMb != total || memoryBar.AvailableMb != available || memoryBar.GameMb != allocation)
            {
                memoryBar.TotalMb = total;
                memoryBar.AvailableMb = available;
                memoryBar.GameMb = allocation;
                memoryBar.Invalidate();
            }
        }

        private void RefreshAllContent()
        {
            if (initializing) return;
            int contentIndex = tabs.SelectedIndex - 2;
            if (contentIndex >= 0 && contentIndex < pages.Count) RefreshContent(pages[contentIndex]);
        }

        private static bool MatchesExtension(string file, string[] extensions)
        {
            foreach (string ext in extensions)
                if (file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void RefreshContent(ContentPage page)
        {
            if (page.List == null) return;
            if (page.SearchTimer != null) page.SearchTimer.Stop();
            string game = null;
            page.List.BeginUpdate();
            try
            {
                page.List.Items.Clear();
                page.InstanceLabel.Text = selectedProfile == null ?
                    "当前游戏：" + (SelectedVersion.Length == 0 ? "未选择实例" : SelectedVersion + " · 本地目录") :
                    "当前游戏：" + (selectedProfile.name ?? selectedProfile.version) + "  ·  " + selectedProfile.version;
                game = GameDirectory();
                if (game == null) { page.Location.Text = "请先选择有效的游戏目录。"; return; }
                var folder = Path.Combine(game, page.Folder);
                page.Location.Text = folder;
                if (!Directory.Exists(folder)) return;
                var files = Directory.GetFiles(folder);
                var search = page.Search.Text;
                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
                foreach (var file in files)
                {
                    var filename = Path.GetFileName(file);
                    if (!MatchesExtension(filename, page.Extensions)) continue;
                    if (search.Length > 0 && filename.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    var info = new FileInfo(file);
                    var details = page.Folder == "mods" ? ModInfo(info) : (page.Folder == "shaderpacks" ? "光影 ZIP" : "材质 ZIP");
                    var row = new ListViewItem(new[] { filename, Localization.T(details), (info.Length / 1048576.0).ToString("0.0") + " MB" });
                    row.Tag = file;
                    page.List.Items.Add(row);
                }
            }
            catch (Exception error) { page.Location.Text = "读取失败：" + error.Message; }
            finally
            {
                page.List.EndUpdate();
                if (page.EmptyState != null)
                {
                    page.EmptyState.Text = game == null ?
                        "请先选择游戏实例\n\n选好实例后，即可在这里添加和浏览文件。" :
                        "这里还没有匹配的文件\n\n可以点击“导入文件”，或直接拖入对应文件。";
                    page.EmptyState.Visible = page.List.Items.Count == 0;
                    if (page.EmptyState.Visible) page.EmptyState.BringToFront();
                }
            }
        }

        private string ModInfo(FileInfo info)
        {
            var file = info.FullName;
            if (file.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) return "已禁用";
            ModInfoCacheEntry cached;
            if (modInfoCache.TryGetValue(file, out cached) && cached.Length == info.Length &&
                cached.ModifiedTicks == info.LastWriteTimeUtc.Ticks) return cached.Description;
            string description;
            try
            {
                using (var archive = ZipFile.OpenRead(file))
                {
                    var entry = archive.GetEntry("fabric.mod.json");
                    if (entry == null) description = "JAR（无 Fabric 元数据）";
                    else using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                    {
                        var data = json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                        var name = data.ContainsKey("name") ? Convert.ToString(data["name"]) : "Fabric 模组";
                        var version = data.ContainsKey("version") ? Convert.ToString(data["version"]) : "";
                        description = name + (version.Length == 0 ? "" : " · " + version);
                    }
                }
            }
            catch { description = "JAR（元数据不可读）"; }
            if (modInfoCache.Count > 2000) modInfoCache.Clear();
            modInfoCache[file] = new ModInfoCacheEntry { Length = info.Length,
                ModifiedTicks = info.LastWriteTimeUtc.Ticks, Description = description };
            return description;
        }

        private void ImportFiles(ContentPage page)
        {
            var game = GameDirectory();
            if (game == null) { MessageBox.Show(this, "请先选择有效的游戏目录。", "无法导入"); return; }
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "导入本地" + page.Folder + "文件";
                dialog.Filter = "支持的文件 (" + page.Filter + ")|" + page.Filter + "|所有文件 (*.*)|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ImportPaths(page, dialog.FileNames);
            }
        }

        private void ImportPaths(ContentPage page, string[] sources)
        {
            var game = GameDirectory();
            if (game == null) { MessageBox.Show(this, "请先选择有效的游戏实例。", "无法导入"); return; }
            var folder = Path.Combine(game, page.Folder);
            Directory.CreateDirectory(folder);
            int copied = 0, skipped = 0;
            foreach (var source in sources)
            {
                if (!File.Exists(source) || !MatchesExtension(source, page.Extensions)) { skipped++; continue; }
                var target = Path.Combine(folder, Path.GetFileName(source));
                if (File.Exists(target)) { skipped++; continue; }
                try { File.Copy(source, target, false); copied++; }
                catch (Exception error) { MessageBox.Show(this, error.Message, "导入失败"); skipped++; }
            }
            RefreshContent(page);
            MessageBox.Show(this, "已添加 " + copied + " 个，跳过 " + skipped + " 个。重名文件不会覆盖。", "添加完成");
        }

        private void OpenFolder(ContentPage page)
        {
            var game = GameDirectory();
            if (game == null) { MessageBox.Show(this, "请先选择有效的游戏目录。", "无法打开"); return; }
            var folder = Path.Combine(game, page.Folder);
            Directory.CreateDirectory(folder);
            Process.Start("explorer.exe", "\"" + folder + "\"");
            RefreshContent(page);
        }

        private void StartGame(string endpoint = null, LanRoom hosting = null)
        {
            if(worldBusy){Toast("请等待存档操作结束 / Wait for the save operation");return;}
            if (SelectedVersion.Length == 0) { MessageBox.Show(this, "请先扫描并选择游戏版本。"); return; }
            if (String.IsNullOrWhiteSpace(nameBox.Text) && !PromptForPlayerName()) return;
            if (!IsValidPlayerId(nameBox.Text))
            { UpdatePlayerIdValidation(); MessageBox.Show(this, "玩家 ID 含有不支持的文字或符号，无法启动游戏。"); nameBox.Focus(); return; }
            var gameDir = GameDirectory();
            if (gameDir == null) { MessageBox.Show(this, "游戏目录无效，请重新选择或扫描实例。", "启动失败"); return; }
            var launcher = Path.Combine(home, "launcher.py");
            var python = Path.Combine(home, "python", "python.exe");
            if (!File.Exists(launcher) || !File.Exists(python))
            { MessageBox.Show(this, "启动器文件不完整，请重新解压整个便携包。"); return; }
            int memoryMb = SelectedMemoryMb();
            int totalMb, availableMb;
            if (MemoryPlanner.TryRead(out totalMb, out availableMb) &&
                memoryMb > Math.Max(0, availableMb - 512) &&
                MessageBox.Show(this, "当前可用内存不足以稳妥地分配 " + memoryMb +
                    " MB 给游戏。仍要继续启动吗？", "内存不足",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            SaveSettings();
            var version = SelectedVersion;
            LaunchMonitorForm monitor = null;
            try
            {
                var args = QuoteCommandArg(launcher) + " launch " + QuoteCommandArg(GameRoot) +
                    " " + QuoteCommandArg(version) + " " + QuoteCommandArg(nameBox.Text) +
                    " " + memoryMb;
                if (SelectedCustomResolution()) args += " " + SelectedWidth() + " " + SelectedHeight();
                args += " --game-dir " + QuoteCommandArg(gameDir);
                if (hosting != null && hosting.helper) args += " --lan-helper";
                if (endpoint != null) args += " --lan " + QuoteCommandArg(endpoint);
                var info = new ProcessStartInfo(python, args)
                { WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                monitor = new LaunchMonitorForm(home, gameDir, version);
                if (endpoint == null) {
                    monitor.LanGame=gameDir;
                    monitor.LanVersion=version;
                    monitor.LanPlayer=nameBox.Text;
                }
                var currentMonitor = monitor;
                monitor.GameFinished += delegate { activeLaunches.Remove(currentMonitor); };
                activeLaunches.Add(monitor);
                monitor.Show(this);
                if (hosting != null) AttachLan(monitor, hosting);
                monitor.Begin(info);
            }
            catch (Exception error)
            {
                if (monitor != null) { activeLaunches.Remove(monitor); monitor.Close(); }
                MessageBox.Show(this, error.Message, "启动失败");
            }
        }

        private static string QuoteCommandArg(string value)
        {
            if (String.IsNullOrEmpty(value) || value.IndexOf('"') >= 0)
                throw new InvalidDataException("启动参数包含不支持的字符。");
            return "\"" + (value.EndsWith("\\", StringComparison.Ordinal) ? value + "." : value) + "\"";
        }

        private static bool IsValidPlayerId(string value)
        {
            return !String.IsNullOrEmpty(value) && value.Length <= 16 &&
                System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[A-Za-z0-9\u3400-\u9FFF\uF900-\uFAFF]+\z");
        }

        private bool PromptForPlayerName()
        {
            using (var dialog = new Form())
            {
                dialog.Text = "设置玩家名字";
                dialog.ClientSize = new Size(440, 215);
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Font = Font;
                dialog.BackColor = Color.White;
                var title = Label("设置一个名字吧", 22, 18, 380);
                title.Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold);
                title.ForeColor = Accent;
                dialog.Controls.Add(title);
                var hint = Label("玩家 ID（1–16 位英文字母、常用汉字或数字）", 22, 58, 395);
                hint.ForeColor = Color.DimGray;
                dialog.Controls.Add(hint);
                var input = new TextBox { Location = new Point(22, 89), Size = new Size(395, 28),
                    MaxLength = 16, Text = nameBox.Text.Trim() };
                dialog.Controls.Add(input);
                var error = Label("", 22, 123, 390);
                error.ForeColor = Color.Firebrick;
                dialog.Controls.Add(error);
                var confirm = Button("保存并启动", 254, 164, 163);
                confirm.Size = new Size(163, 36);
                StylePrimary(confirm);
                confirm.Click += delegate
                {
                    var value = input.Text.Trim();
                    if (!IsValidPlayerId(value))
                    { error.Text = "请输入有效的玩家 ID。"; input.Focus(); return; }
                    nameBox.Text = value;
                    SaveSettings();
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                };
                dialog.Controls.Add(confirm);
                var cancel = Button("取消", 156, 164, 86);
                cancel.Size = new Size(86, 36);
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = confirm;
                dialog.CancelButton = cancel;
                dialog.Shown += delegate { input.Focus(); };
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }

        private void UpdatePlayerIdValidation()
        {
            nameErrorLabel.Text = String.IsNullOrEmpty(nameBox.Text) || IsValidPlayerId(nameBox.Text) ? "" :
                "不支持该文字或符号";
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private void LoadSettings()
        {
            try
            {
                var path = Path.Combine(home, "settings.json");
                if (File.Exists(path)) saved = json.Deserialize<Settings>(File.ReadAllText(path, Encoding.UTF8)) ?? new Settings();
            }
            catch { saved = new Settings(); }
            saved.root = ResolveStoredPath(saved.root);
            saved.gameDir = ResolveStoredPath(saved.gameDir);
            saved.instancesDir = ResolveStoredPath(saved.instancesDir);
            rootBox.Text = !String.IsNullOrWhiteSpace(saved.root) ? saved.root : Path.Combine(home, "game");
            instanceLocationBox.Text = !String.IsNullOrWhiteSpace(saved.instancesDir) ? saved.instancesDir : DefaultInstancesDirectory;
            nameBox.Text = !String.IsNullOrWhiteSpace(saved.username) ? saved.username : "";
            int storedMb = saved.memoryMb > 0 ? saved.memoryMb :
                saved.memory > 0 ? saved.memory * 1024 : 4096;
            memoryMbBox.Value = Math.Max(1024, Math.Min((int)memoryMbBox.Maximum, storedMb));
            customMemory.Checked = saved.memoryMode == "custom" ||
                (String.IsNullOrEmpty(saved.memoryMode) && saved.memory > 0);
            automaticMemory.Checked = !customMemory.Checked;
            UpdateMemoryMode();
            widthBox.Value = Math.Max(640, Math.Min(7680, saved.width == 0 ? 1280 : saved.width));
            heightBox.Value = Math.Max(480, Math.Min(4320, saved.height == 0 ? 720 : saved.height));
            customResolution.Checked = saved.customResolution;
        }

        private void SaveSettings()
        {
            try
            {
                var value = new Settings { root = PortablePath(GameRoot), version = SelectedVersion, username = nameBox.Text,
                    memory = (int)memoryMbBox.Value / 1024,
                    memoryMb = (int)memoryMbBox.Value,
                    memoryMode = customMemory.Checked ? "custom" : "auto",
                    width = (int)widthBox.Value, height = (int)heightBox.Value,
                    customResolution = customResolution.Checked, gameDir = PortablePath(activeGameDir),
                    instancesDir = PortablePath(instanceLocationBox.Text.Trim()) };
                File.WriteAllText(Path.Combine(home, "settings.json"), json.Serialize(value), new UTF8Encoding(false));
            }
            catch (Exception error) { MessageBox.Show(this, "设置无法保存：" + error.Message, "提示"); }
        }
    }

    internal static class Program
    {
        private const string WindowTitle = "Z启动器 · 离线版";

        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        private static void BringExistingWindowForward()
        {
            IntPtr window = IntPtr.Zero;
            EnumWindows(delegate(IntPtr candidate, IntPtr parameter)
            {
                var title = new StringBuilder(128);
                var className = new StringBuilder(128);
                GetWindowText(candidate, title, title.Capacity);
                GetClassName(candidate, className, className.Capacity);
                if ((title.ToString().StartsWith(WindowTitle, StringComparison.Ordinal) ||
                    title.ToString().StartsWith("Z Launcher · Offline Edition", StringComparison.Ordinal)) &&
                    className.ToString().StartsWith("WindowsForms10.Window", StringComparison.Ordinal))
                {
                    window = candidate;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            if (window == IntPtr.Zero) return;
            ShowWindow(window, 9); // SW_RESTORE: restores a minimized window.
            SetForegroundWindow(window);
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Localization.Initialize(AppDomain.CurrentDomain.BaseDirectory);
            bool isFirstInstance;
            using (var singleInstance = new Mutex(false, @"Local\ZLauncherOfflineSingleInstance", out isFirstInstance))
            {
                if (!isFirstInstance)
                {
                    BringExistingWindowForward();
                    MessageBox.Show("已经启动，请勿重复启动。", WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    BringExistingWindowForward();
                    return;
                }
                if (FirstRun.Accept(AppDomain.CurrentDomain.BaseDirectory)) Application.Run(new MainForm());
            }
        }
    }
}
