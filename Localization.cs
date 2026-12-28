using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace QidongqiPortable
{
    // Add future languages here; launcher state stays separate from language preference.
    internal static class Localization
    {
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "在启动页选择实例后创建房间。进入单人世界，按 Esc → 对局域网开放。", "Select an instance, host a game, then press Esc > Open to LAN in your world." },
            { "开放后同一子网可下载游戏、模组和配置，请只在可信网络共享。停止共享后仍需退出世界来结束联机。", "Only share on a trusted LAN. Peers can download game files, mods and configs. Leave the world to end play." },
            { "附近的房间      可选填房主 IPv4 地址 →", "Nearby games    Optional host IPv4 →" },
            { "请与房主核对校验码。加入将安装并运行对方提供的游戏和模组。", "Verify the fingerprint with the host. Joining installs and runs their game files and mods." },
            { "Fabric 房主临时加载 OfflineLAN（需 Fabric API，首次从 Modrinth 下载）", "Fabric host: load OfflineLAN for this session (requires Fabric API, downloads from Modrinth)" },
            { "填写游戏端口", "Enter game port" }, { "加入局域网房间", "Joining LAN game" },
            { "未发现房间。请检查同一 Wi-Fi、网络隔离和防火墙，或填入房主 IP 后搜索。", "No games found. Check Wi-Fi, network isolation and firewall, or enter the host IP." },
            { "选择房间后加入。相同联机实例会优先复用。", "Select a room to join. Matching LAN instances are reused." },
            { "局域网联机", "LAN Play" }, { "导出联机整合包", "Export LAN pack" },
            { "创建房间", "Host game" }, { "停止共享", "Stop sharing" }, { "搜索房间", "Find games" },
            { "信任并加入", "Trust & join" }, { "房主", "Host" }, { "校验码", "Fingerprint" },
            { "联机包", "LAN pack" }, { "Z启动器", "Z Launcher" }, { "Z启动器 · 正版登录测试版", "Z Launcher · Microsoft Preview" },
            { "Z启动器 · 正版登录测试版 1.7.1", "Z Launcher · Microsoft Preview 1.7.1" },
            { "轻量 · 本地实例 · 独立配置", "Lightweight · Local instances · Independent settings" },
            { "本地启动 · 离线身份\n联网仅用于安装", "Offline launch\nOnline only for installs" },
            { "▶  启动", "▶  Play" }, { "▦  游戏资源库", "▦  Library" },
            { "◇  资源管理", "◇  Resources" }, { "● 离线", "● Offline" },
            { "▶   启动游戏", "▶   Play" }, { "◫   游戏资源库", "◫   Game Library" },
            { "◇   模组管理", "◇   Mods" }, { "✦   光影包", "✦   Shaders" },
            { "▣   材质包", "▣   Resource Packs" }, { "▤   实例维护", "▤   Maintenance" },
            { "⚙  设置", "Settings" }, { "启动游戏", "Play" }, { "游戏资源库", "Game Library" },
            { "资源管理", "Resources" }, { "游戏列表", "Game List" }, { "模组", "Mods" },
            { "模组 JAR", "Mod JAR" }, { "光影包", "Shaders" }, { "材质包", "Resource Packs" },
            { "开始", "Start" }, { "玩家与实例", "Player & Instances" },
            { "离线玩家", "Offline Player" }, { "●  可自定义昵称", "●  Custom nickname" },
            { "玩家 ID", "Player ID" }, { "游戏实例", "Game Instance" },
            { "选择已安装的游戏实例", "Select an installed instance" },
            { "尚未选择实例，可在右侧扫描本地游戏。", "No instance selected. Scan for games on the right." },
            { "设置当前实例的内存与分辨率…", "Configure instance memory and resolution…" },
            { "布局参考 PCL · 龙腾猫跃（非官方）", "Layout inspired by PCL · Longteng Maoyue (unofficial)" },
            { "布局参考 PCL · 龙腾猫跃\n第三方独立实现", "PCL layout · Longteng Maoyue\nUnofficial third-party" },
            { "离线身份不能进入开启正版验证的服务器。", "Offline accounts cannot join servers requiring online authentication." },
            { "▶  启动游戏", "▶  Play Game" }, { "＋  新游戏", "＋  New Game" },
            { "↓  导入整合包", "↓  Import Modpack" }, { "导入整合包", "Import Modpack" },
            { "本地游戏", "Local Game" },
            { "选择完整游戏目录，扫描其中的可用版本", "Select a complete game directory to scan available versions" },
            { "浏览…", "Browse…" }, { "游戏版本", "Game Version" }, { "扫描版本", "Scan Versions" },
            { "全局默认 · 内存分配", "Global Default · Memory" },
            { "实例可单独覆盖；自动模式每次启动前重新计算。", "Instance overrides allowed; auto recalculates at launch." },
            { "自动分配", "Automatic" }, { "自定义", "Custom" }, { "已使用内存", "Memory Used" },
            { "全局默认预览", "Global Default Preview" },
            { "全局默认 · 窗口与启动", "Global Default · Window and Launch" },
            { "自定义启动分辨率", "Custom launch resolution" }, { "宽度", "Width" }, { "高度", "Height" },
            { "当前游戏：未选择实例", "Current game: no instance selected" },
            { "请选择游戏目录和版本。", "Select a game directory and version." },
            { "搜索文件名", "Search filenames" }, { "刷新", "Refresh" },
            { "导入文件", "Import Files" }, { "打开文件夹", "Open Folder" },
            { "文件名", "Filename" }, { "信息", "Info" }, { "大小", "Size" },
            { "可将对应文件拖到上方列表中添加；重名文件不会覆盖。", "Drag files onto the list above. Existing files will not be overwritten." },
            { "检查依赖与冲突", "Check Dependencies" }, { "检查更新", "Check Updates" },
            { "在线搜索兼容模组", "Find Compatible Mods" },
            { "按当前实例的游戏版本与加载器筛选；在线操作仅在点击后联网。", "Filtered by this instance's game version and loader. Online access occurs only when requested." },
            { "将完整游戏 ZIP 放进启动器目录的 game-library 文件夹", "Put complete game ZIPs in the launcher's game-library folder" },
            { "选好游戏和加载器后，点击创建并选择实例保存位置；资源 ZIP 始终保持原样。", "Choose a game and loader, then create an instance. The source ZIP remains unchanged." },
            { "打开资源库文件夹", "Open Library Folder" }, { "刷新资源列表", "Refresh Library" },
            { "本机资源", "Local Files" }, { "官方版本", "Official Versions" },
            { "加载官方列表", "Load Official List" }, { "加载官方版本列表", "Load Official Versions" },
            { "游戏 ZIP", "Game ZIP" }, { "可用版本", "Versions" }, { "状态", "Status" },
            { "ZIP 大小", "ZIP Size" }, { "默认保存位置", "Save To" },
            { "启动版本", "Game Version" }, { "实例名称", "Instance Name" },
            { "模组加载器", "Mod Loader" }, { "加载器版本", "Loader Version" },
            { "同时安装 Fabric API", "Install Fabric API too" }, { "Fabric API 版本", "API Version" },
            { "创建独立实例", "Create Instance" },
            { "请选择游戏 ZIP；创建实例不会修改原始 ZIP。", "Select a game ZIP. Creating an instance will not modify it." },
            { "从 Minecraft 官方版本列表选择并下载游戏本体", "Choose a Minecraft version from the official list" },
            { "加载列表只读取版本信息；选定并点击下载后，完整游戏资源才会保存到 game-library。", "Loading the list reads only version metadata. Game files download only after you select a version." },
            { "搜索版本", "Search Versions" }, { "类型", "Type" },
            { "下载后存入 game-library", "Downloads go to game-library" },
            { "发布时间", "Release Date" }, { "本机状态", "Local Status" },
            { "下载所选版本", "Download Selected Version" },
            { "点击“加载官方列表”后显示版本；选择版本并点击下载时才会获取完整游戏文件。", "Load the official list, then choose a version. Game files download only when you click Download." },
            { "正式版", "Release" }, { "快照版", "Snapshot" }, { "旧版本", "Older" },
            { "全部", "All" }, { "已有本机资源", "Already Downloaded" }, { "可下载", "Available" },
            { "可创建实例", "Ready" }, { "结构有误", "Invalid Structure" },
            { "不安装（原版）", "None (Vanilla)" }, { "不安装", "None" },
            { "由游戏决定", "Game Default" }, { "自动分配（每次启动时计算）", "Automatic (each launch)" },
            { "全局", "Global" }, { "单独", "Override" }, { "保存", "Save" },
            { "保存并启动", "Save and Play" }, { "全部跟随全局", "Use Global Defaults" },
            { "此实例单独设置内存", "Override memory for this instance" },
            { "此实例单独设置分辨率", "Override resolution for this instance" },
            { "此实例的启动设置", "Instance Launch Settings" },
            { "未单独设置的项目会跟随全局默认值。", "Other settings follow the global defaults." },
            { "内存分配", "Memory Allocation" }, { "启动分辨率", "Launch Resolution" },
            { "复制实例", "Copy Instance" }, { "启动选中", "Play Selected" },
            { "浏览并扫描目录", "Browse & Scan" }, { "移除列表记录", "Remove from List" },
            { "移除记录", "Remove Entry" }, { "本地", "Local" }, { "本地扫描", "Local Scan" },
            { "来源", "Source" }, { "位置", "Location" }, { "名称", "Name" },
            { "删除游戏实例", "Delete Instance" }, { "删除本地文件", "Delete Local Files" },
            { "仅删除游戏列表", "Remove from List Only" }, { "取消", "Cancel" },
            { "关闭", "Close" }, { "现在开始", "Start Now" }, { "暂时不了", "Not Now" },
            { "游戏已经准备就绪", "Your game is ready" },
            { "下载完成，现在我们就开始游戏吧", "Download complete. Let's play!" },
            { "选择模组加载器", "Choose a Mod Loader" },
            { "不需要加载器可保留“原版”。加载器版本会从官方源读取。", "Keep Vanilla if you do not need a loader. Versions come from official sources." },
            { "加载器", "Loader" }, { "下一步：选择保存位置", "Next: Choose Location" },
            { "将创建原版游戏实例。", "A vanilla instance will be created." },
            { "正在取消…", "Cancelling…" }, { "取消安装", "Cancel Install" },
            { "设置一个名字吧", "Choose a Player Name" }, { "设置玩家名字", "Set Player Name" },
            { "提示", "Notice" }, { "启动失败", "Launch Failed" },
            { "导入失败", "Import Failed" }, { "创建实例", "Create Instance" },
            { "创建游戏实例", "Create Game Instance" }, { "下载官方版本", "Download Official Version" },
            { "实例维护", "Instance Maintenance" }, { "模组管理", "Mod Management" },
            { "模组更新", "Mod Updates" }, { "确认安装", "Confirm Installation" },
            { "操作进行中", "Operation in Progress" }, { "游戏运行中", "Game Running" },
            { "内存不足", "Low Memory" }, { "来源说明", "Source Information" },
            { "已下载游戏 ZIP；可稍后在资源库中创建实例。", "The ZIP is saved. You can create an instance later from the library." },
            { "资源库中还没有游戏 ZIP\n\n把完整游戏压缩包放入 game-library 文件夹，然后点击“刷新资源列表”。", "No game ZIPs in the library yet.\n\nPut a complete game archive in game-library, then refresh." },
            { "尚未选择实例", "No instance selected" },
            { "找不到 versions 文件夹，请选择完整的 .minecraft 根目录。", "No versions folder found. Select a complete .minecraft root folder." },
            { "请先选择游戏实例\n\n选好实例后，可在这里管理模组，也支持拖入文件。", "Select a game instance first.\n\nThen manage mods here or drag files into the window." },
            { "请先选择游戏实例\n\n选好实例后，可在这里管理光影包，也支持拖入文件。", "Select a game instance first.\n\nThen manage shaders here or drag files into the window." },
            { "请先选择游戏实例\n\n选好实例后，可在这里管理材质包，也支持拖入文件。", "Select a game instance first.\n\nThen manage resource packs here or drag files into the window." },
            { "当前实例：未选择", "Current instance: none selected" },
            { "所有操作只作用于当前实例；导出整合包默认不包含存档，存档可单独备份。", "Actions affect only the current instance. Modpack exports exclude saves by default; back up saves separately." },
            { "导出整合包", "Export Modpack" }, { "备份存档", "Back Up Saves" },
            { "检查缺失文件", "Check Missing Files" }, { "修复缺失文件", "Repair Missing Files" },
            { "修复优先使用本机 game-library 中的完整游戏 ZIP；没有可用资源时才联网获取官方游戏文件。 不会自动替换模组、配置或存档，加载器专属文件可能需要重新安装加载器。", "Repair uses a complete ZIP from game-library first, and downloads official files only if needed. Mods, settings, and saves are not replaced. Loader-specific files may require reinstalling the loader." },
            { "修复优先使用本机 game-library 中的完整游戏 ZIP；没有可用资源时才联网获取官方游戏文件。\n不会自动替换模组、配置或存档，加载器专属文件可能需要重新安装加载器。", "Repair uses a complete ZIP from game-library first, and downloads official files only if needed.\nMods, settings, and saves are not replaced. Loader-specific files may require reinstalling the loader." },
            { "当前实例：", "Current instance: " }, { "选择一个实例后，可以检查文件或创建副本。", "Select an instance to check files or create a copy." },
            { "检查游戏文件", "Check Game Files" }, { "修复实例", "Repair Instance" },
            { "选择新实例的保存位置", "Choose where to save the new instance" },
            { "操作已取消。未完成的临时文件可检查后清理。", "Operation cancelled. Check and clean up any unfinished temporary files." },
            { "目标 ZIP 已存在，请选择新文件名。", "That ZIP already exists. Choose another filename." },
            { "请先在启动页选择游戏实例。", "Select a game instance on the Play page first." },
            { "请先在启动页选择有效的游戏实例。", "Select a valid game instance on the Play page first." },
            { "只补齐缺失的游戏本体与资源文件；没有本地来源时将联网下载。继续吗？", "Only missing game and asset files will be restored. If no local copy is available, files will be downloaded. Continue?" },
            { "实例维护操作超时，请检查磁盘和网络。", "Maintenance timed out. Check disk space and network." },
            { "实例维护操作失败。", "Maintenance failed." },
            { "实例维护组件缺失，请重新解压完整启动器。", "Maintenance component missing. Reinstall the launcher." },
            { "维护组件未返回结果。", "Maintenance returned no result." },
            { "查看详细日志", "Show Detailed Log" }, { "收起详细日志", "Hide Detailed Log" },
            { "导出日志", "Export Logs" }, { "关闭窗口", "Close Window" },
            { "取消启动", "Cancel Launch" }, { "隐藏窗口", "Hide Window" },
            { "启动日志会自动保存在启动器目录；可随时展开查看。", "Launch logs are saved in the launcher folder. Expand this panel at any time." },
            { "分享日志前，请检查其中是否包含用户名、路径或服务器地址。", "Before sharing logs, check for usernames, paths, and server addresses." },
            { "Java 会保存在启动器的 runtimes 文件夹，后续启动直接复用。", "Java is saved in runtimes and reused on future launches." },
            { "正在准备 Minecraft", "Preparing Minecraft" }, { "已准备好", "Ready" },
            { "正在取消启动…", "Cancelling launch…" },
            { "退出代码 0。完整启动记录已保存在启动器 logs 文件夹。", "Exit code 0. Full launch log saved in the launcher's logs folder." },
            { "未完成的 Java 下载会保留缓存，下次启动可继续。", "Partial Java downloads remain cached for the next launch." },
            { "已生成初步诊断；详细日志和导出选项见下方。", "Initial diagnosis is ready. Details and export options are below." },
            { "所选文件已经存在，请换一个文件名。", "The selected file exists. Choose another name." },
            { "日志可能包含用户名、文件路径或服务器地址，请检查后再分享。", "Logs may contain usernames, file paths, or server addresses. Review them before sharing." },
            { "保存游戏诊断日志", "Save Game Diagnostics" },
            { "游戏崩溃 · 初步诊断", "Game Crash · Initial Diagnosis" },
            { "Z启动器 · 游戏运行", "Z Launcher · Game Running" },
            { "搜索兼容模组 · Modrinth", "Find Compatible Mods · Modrinth" },
            { "模组依赖与冲突检查", "Mod Dependencies & Conflicts" },
            { "安装所选模组与必需依赖", "Install Mod and Required Dependencies" },
            { "兼容模组更新", "Compatible Mod Updates" },
            { "搜索", "Search" }, { "说明", "Description" },
            { "未发现可识别的兼容更新。未知来源或未收录的模组不会显示。", "No recognized compatible updates found. Unknown or unlisted mods are not shown." },
            { "未发现已识别的缺失依赖或冲突。", "No recognized missing dependencies or conflicts found." },
            { "正在查询 Modrinth 的兼容更新…", "Checking Modrinth for compatible updates…" },
            { "模组操作超时，请检查网络后重试。", "Mod operation timed out. Check your connection and retry." },
            { "模组管理操作失败。", "Mod management failed." },
            { "模组管理组件缺失，请重新解压完整启动器。", "Mod management component missing. Reinstall the launcher." },
            { "模组管理组件未返回结果。", "Mod management returned no result." },
            { "操作已取消。", "Operation cancelled." },
            { "正在取消，请稍候……", "Cancelling, please wait…" },
            { "正在准备，请稍候……", "Preparing, please wait…" },
            { "下载完成，但资源库没有找到该 ZIP。请刷新本机资源列表。", "Download finished, but the ZIP is missing from the library. Refresh local files." },
            { "下载的 ZIP 中没有可创建的游戏版本。", "The downloaded ZIP has no usable game version." },
            { "请等待加载器版本列表加载完毕，并选择一个版本。", "Wait for loader versions to load, then choose one." },
            { "已经启动，请勿重复启动。", "Z Launcher is already running." },
            { "设置无法保存：", "Could not save settings: " },
            { "安装或导入仍在进行。可以点击顶部“取消安装”，等待清理完成后再关闭。", "Installation or import is still running. Cancel it and wait for cleanup before closing." },
            { "游戏仍在运行。关闭启动器后，将无法在游戏崩溃时弹出导出日志提示。仍要关闭吗？", "The game is still running. Closing the launcher will disable crash-log prompts. Close anyway?" },
            { "已有该版本资源，请勿重复下载。需要下载，请先删除 game-library 里的对应版本。", "This version is already in the library. Remove its ZIP before downloading again." },
            { "请先选择有效的游戏目录。", "Select a valid game directory first." },
            { "请先选择有效的游戏实例。", "Select a valid game instance first." },
            { "请先扫描并选择游戏版本。", "Scan and select a game version first." },
            { "游戏目录无效，请重新选择或扫描实例。", "The game directory is invalid. Select or scan the instance again." },
            { "启动器文件不完整，请重新解压整个便携包。", "Launcher files are incomplete. Reinstall the launcher." },
            { "请输入有效的玩家 ID。", "Enter a valid Player ID." },
            { "操作失败：", "Operation failed: " }, { "搜索失败：", "Search failed: " },
            { "安装失败：", "Installation failed: " }, { "更新检查失败", "Update check failed" },
            { "模组检查失败：", "Mod check failed: " },
            { "该目录没有找到可用的游戏版本。", "No usable game versions were found in this folder." },
            { "该整合包还需要在线下载模组，离线导入不支持。请提供含全部模组文件的整合包。", "This modpack requires online mod downloads and cannot be imported offline. Provide a pack with all mod files." },
            { "官方版本列表为空。 ", "The official version list is empty." },
            { "官方下载安装进程没有返回结果。", "The official downloader returned no result." },
            { "官方下载安装进程失败。", "The official downloader failed." },
            { "官方下载超时，请检查网络连接后重试。", "Official download timed out. Check your connection and retry." },
            { "还没有游戏实例，请先扫描或导入。", "No game instances yet. Scan or import one first." },
            { "加载器安装结果不完整。", "The loader installation result is incomplete." },
            { "加载器安装进程没有返回结果。", "The loader installer returned no result." },
            { "加载器安装进程失败。", "The loader installer failed." },
            { "加载器操作超时，请检查官方站点或代理连接后重试。", "Loader operation timed out. Check the official site or proxy and retry." },
            { "将按原版创建实例；原始 ZIP 不会更改。", "A vanilla instance will be created. The source ZIP will remain unchanged." },
            { "没有找到已安装的游戏版本。", "No installed game versions found." },
            { "内置的整合包导入组件缺失；请重新解压完整启动器。", "Modpack importer missing. Reinstall the launcher." },
            { "内置官方游戏下载组件缺失，请重新解压完整启动器。", "Official downloader missing. Reinstall the launcher." },
            { "内置加载器安装组件缺失，请重新解压完整启动器。", "Loader installer missing. Reinstall the launcher." },
            { "启动参数包含不支持的字符。", "Launch arguments contain unsupported characters." },
            { "请先选择游戏版本。", "Select a game version first." },
            { "请先在列表中选择一个游戏。", "Select a game from the list first." },
            { "请选择完整的实例保存路径。", "Choose a complete instance save path." },
            { "请选择已存在的完整文件夹路径。", "Choose an existing folder with a complete path." },
            { "扫描结果", "Scan Results" },
            { "扫描失败，请检查资源库文件夹是否可访问。", "Scan failed. Check access to the library folder." },
            { "删除文件会一并删除该实例的模组、配置和存档，无法撤销。", "Deleting files also removes this instance's mods, settings, and saves. This cannot be undone." },
            { "删除游戏实例 · 请选择处理方式", "Delete Instance · Choose an Action" },
            { "所选版本已有加载器；要安装新加载器，请选同一 ZIP 中的原版游戏版本。", "The selected version already has a loader. Choose the vanilla version in the same ZIP to install another." },
            { "所选的实例保存位置不存在。", "The selected instance save location does not exist." },
            { "添加完成", "Files Added" },
            { "玩家 ID 含有不支持的文字或符号，无法启动游戏。", "Player ID contains unsupported characters; the game cannot launch." },
            { "玩家 ID（1–16 位英文字母、常用汉字或数字）", "Player ID (1–16 letters, Chinese characters, or digits)" },
            { "未选择实例", "No instance selected" }, { "文件", "File" },
            { "下载参数无效。", "Invalid download arguments." },
            { "下载结果缺少完整游戏 ZIP。 ", "The download did not produce a complete game ZIP." },
            { "新实例创建后无法选中。 ", "The new instance could not be selected." },
            { "选择包含 versions 的 .minecraft 根目录", "Select a .minecraft root folder containing versions" },
            { "选择包含 versions、libraries、assets 的 .minecraft 根目录", "Select a .minecraft root containing versions, libraries, and assets" },
            { "选择本地 ZIP 或 Modrinth .mrpack 整合包", "Choose a local ZIP or Modrinth .mrpack" },
            { "选择此游戏实例的保存文件夹；启动器将在其中创建独立的 game-... 子目录", "Choose where to save this instance; a separate game-... folder will be created there" },
            { "选择新游戏实例要保存的文件夹；启动器会在其中创建独立的 game-... 子目录", "Choose where to save the new instance; a separate game-... folder will be created there" },
            { "选择整合包实例的保存位置；启动器会在所选文件夹内创建新的独立实例子目录", "Choose where to save the modpack instance; a separate folder will be created there" },
            { "选中并切换", "Select and Switch" },
            { "已取消创建，未修改游戏文件。", "Creation cancelled. Game files were not changed." },
            { "已取消创建实例；未完成的临时实例已清理。", "Instance creation cancelled. Temporary files were cleaned up." },
            { "已取消导入；已下载部分可在下次重试时续传。", "Import cancelled. Downloaded parts can resume next time." },
            { "已取消下载；已下载部分保留，下次选择同版本会续传。", "Download cancelled. Partial data is kept for resuming." },
            { "已取消选择保存位置，未创建实例。", "No location selected. No instance was created." },
            { "已扫描的本地游戏与导入的整合包", "Scanned local games and imported modpacks" },
            { "游戏仍在运行，请关闭游戏后再删除本地文件。", "The game is still running. Close it before deleting local files." },
            { "有其他游戏记录共用这些文件，不能从此处删除本地文件。", "Other game entries share these files, so they cannot be deleted here." },
            { "这是外部扫描目录，为避免误删共用文件，只能从游戏列表移除。", "This is an externally scanned folder. To avoid deleting shared files, you can only remove it from the list." },
            { "这个游戏的位置已失效。请重新扫描或导入。", "This game's location is no longer valid. Scan or import it again." },
            { "这个 .mrpack 缺少 modrinth.index.json。", "This .mrpack is missing modrinth.index.json." },
            { "找不到 manifest.json；目前支持完整的 CurseForge/HMCL overrides 整合包。", "manifest.json not found. Complete CurseForge/HMCL overrides packs are supported." },
            { "设置", "Settings" }, { "启动器设置", "Launcher Settings" },
            { "语言", "Language" }, { "版本信息", "Version Information" },
            { "当前版本", "Current Version" }, { "界面语言", "Interface Language" },
            { "修改后立即生效，并在下次启动时保持。", "Changes take effect immediately and persist after restart." },
            { "更多设置将在后续版本加入。", "More settings will be added in future versions." }
        };

        // Dynamic labels contain file names, version numbers, or counts. Translate only known UI fragments.
        private static readonly KeyValuePair<string, string>[] Fragments = new[]
        {
            Pair("当前游戏：", "Current game: "), Pair("已选择 ", "Selected "),
            Pair("已选 ", "Selected "), Pair("已加载 ", "Loaded "),
            Pair(" 个官方版本；选择后点击下载。", " official versions. Select one to download."),
            Pair("正在读取 Mojang 官方版本列表……", "Loading Mojang's official version list…"),
            Pair("读取官方版本失败：", "Could not load official versions: "),
            Pair("已有该版本资源，请勿重复下载；若需重新下载，请先删除 game-library 中对应 ZIP。", "This version is already in the library. Remove its ZIP to download it again."),
            Pair("。点击“下载所选版本”才会联网下载游戏本体、依赖库及资源。", ". Click Download to fetch the game, libraries, and assets."),
            Pair("正在下载 ", "Downloading "), Pair("下载完成：", "Download complete: "),
            Pair("；可创建独立实例。", "; ready to create an instance."),
            Pair("下载失败：", "Download failed: "), Pair("读取失败：", "Failed to load: "),
            Pair("扫描资源库失败：", "Library scan failed: "),
            Pair("创建完成：", "Instance created: "), Pair("创建失败：", "Creation failed: "),
            Pair("导入失败：", "Import failed: "), Pair("导入完成：", "Import complete: "),
            Pair("游戏实例：", "Game instance: "), Pair("正在创建游戏实例", "Creating game instance"),
            Pair("正在创建实例并安装加载器……", "Creating instance and installing loader…"),
            Pair("正在解压和创建实例……", "Extracting game and creating instance…"),
            Pair("正在扫描游戏资源库，界面仍可继续使用……", "Scanning the library. You can keep using the launcher…"),
            Pair("正在查找本地游戏 ZIP…", "Looking for local game ZIPs…"),
            Pair(" 个加载器版本。", " loader versions."),
            Pair("已找到 ", "Found "), Pair("正在读取 ", "Loading "),
            Pair(" 的可用版本……", " versions…"), Pair(" 个版本。", " versions."),
            Pair("当前版本  ", "Current version  "),
            Pair(" · 自动", " · Automatic"), Pair(" · 自定义", " · Custom"),
            Pair(" · 本地目录", " · Local directory"),
            Pair("实例设置  ·  内存：", "Instance settings · Memory: "),
            Pair("  /  分辨率：", "  /  Resolution: "),
            Pair(" MB · 全局预览", " MB · Global preview"),
            Pair("游戏 ", "Game "), Pair(" 已下载，选择要加入的模组加载器", " downloaded. Choose a mod loader"),
            Pair("此游戏版本暂无可安装的 ", "No installable "), Pair("。可换一种加载器。", " for this game version. Try another loader."),
            Pair("官方源没有提供此游戏版本的 ", "The official source has no "),
            Pair("；请选择其他加载器。", " for this game version. Choose another loader."),
            Pair("正在从官方源读取 ", "Checking official sources for "),
            Pair(" 可用版本……", " versions…"),
            Pair(" 个 Fabric API 版本。", " Fabric API versions."),
            Pair(" 个加载器版本", " loader versions"),
            Pair("解压后约 ", "About "), Pair(" MB；原始 ZIP 不会更改。", " MB unpacked. The source ZIP will not be changed."),
            Pair("；启动时会按版本元数据检查 Java，缺少则自动下载部署。", "; Java will be checked and downloaded automatically if needed."),
            Pair("；已加入游戏列表。", "; added to the game list."),
            Pair("从 Minecraft 官方下载 “", "Download Minecraft version “"),
            Pair("” 的游戏本体、依赖和资源，保存为 game-library 中的完整 ZIP？\n下载量可能较大。", "” and its libraries/assets into a complete ZIP in game-library?\nThis may be a large download."),
            Pair("从 “", "Create a separate instance from “"),
            Pair("” 创建独立实例？\n版本：", "”?\nVersion: "),
            Pair("\n加载器：", "\nLoader: "), Pair("\n名称：", "\nName: "),
            Pair("\n保存到：", "\nSave to: "), Pair("\n原始 ZIP 不会被修改。", "\nThe source ZIP will not be changed."),
            Pair("当前可用内存不足以稳妥地分配 ", "Available memory may be too low to allocate "),
            Pair(" MB 给游戏。仍要继续启动吗？", " MB to the game. Launch anyway?"),
            Pair("已添加 ", "Added "), Pair(" 个，跳过 ", "; skipped "),
            Pair(" 个。重名文件不会覆盖。", ". Files with the same name were not overwritten."),
            Pair("实例保存位置无效：", "Invalid instance save location: "),
            Pair("删除失败：", "Deletion failed: "),
            Pair("无法读取整合包：", "Could not read modpack: "),
            Pair("无法识别为完整游戏 ZIP：", "Not a complete game ZIP: "),
            Pair("无法保存游戏列表隐藏记录：", "Could not save hidden game entries: "),
            Pair("无法打开 PCL 项目页面：", "Could not open PCL project page: "),
            Pair("游戏列表读取失败：", "Could not read game list: "),
            Pair("游戏列表无法保存：", "Could not save game list: "),
            Pair("下载后的 ZIP 未通过资源库检查：", "Downloaded ZIP failed library validation: "),
            Pair("实例设置 · ", "Instance settings · "),
            Pair("已创建独立副本：", "Separate copy created: "),
            Pair("正在启动 · ", "Launching · "),
            Pair("正在从本地启动 ", "Launching locally: "),
            Pair("游戏异常退出 · ", "Game exited unexpectedly · "),
            Pair("游戏已正常退出 · ", "Game exited normally · "),
            Pair("已取消启动 · ", "Launch cancelled · "),
            Pair("退出代码 ", "Exit code "),
            Pair("日志已保存到：", "Logs saved to: "),
            Pair("导出失败：", "Export failed: "),
            Pair("操作失败：", "Operation failed: ")
        };

        private static KeyValuePair<string, string> Pair(string source, string target)
        { return new KeyValuePair<string, string>(source, target); }

        private static string preferencePath;
        private static bool english;
        private static bool changing;
        private static readonly Dictionary<Control, string> Originals = new Dictionary<Control, string>();
        private static readonly Dictionary<ColumnHeader, string> ColumnOriginals = new Dictionary<ColumnHeader, string>();
        private static readonly HashSet<Form> BoundForms = new HashSet<Form>();

        public static bool IsEnglish { get { return english; } }
        public static event Action LanguageChanged;

        public static void Initialize(string directory)
        {
            preferencePath = Path.Combine(directory, "language.json");
            try
            {
                var stored = File.Exists(preferencePath) ?
                    new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(preferencePath, Encoding.UTF8)) : null;
                english = stored != null && stored.ContainsKey("language") && stored["language"] == "en";
            }
            catch { english = false; }
            Application.Idle += delegate { BindOpenForms(); };
        }

        public static void SetEnglish(bool value)
        {
            if (english == value) return;
            try
            {
                var json = new JavaScriptSerializer().Serialize(new Dictionary<string, string>
                { { "language", value ? "en" : "zh-CN" } });
                File.WriteAllText(preferencePath, json, new UTF8Encoding(false));
            }
            catch (Exception error)
            {
                MessageBox.Show("Could not save language preference: " + error.Message, "Z Launcher");
                return;
            }
            english = value;
            RefreshAll();
            if (LanguageChanged != null) LanguageChanged();
        }

        public static string T(string source)
        {
            if (!english || String.IsNullOrEmpty(source)) return source;
            string exact;
            if (English.TryGetValue(source, out exact)) return exact;
            string output = source;
            foreach (var fragment in Fragments)
                output = output.Replace(fragment.Key, fragment.Value);
            return output;
        }

        private static void BindOpenForms()
        {
            foreach (Form form in Application.OpenForms)
                if (BoundForms.Add(form)) Bind(form);
        }

        private static void Bind(Control control)
        {
            if (!Originals.ContainsKey(control))
            {
                Originals[control] = control.Text;
                var combo = control as ComboBox;
                if (combo != null)
                {
                    combo.FormattingEnabled = true;
                    combo.Format += delegate(object sender, ListControlConvertEventArgs args)
                    { if (args.ListItem is string) args.Value = T((string)args.ListItem); };
                }
                control.TextChanged += delegate
                {
                    if (changing || control.IsDisposed) return;
                    Originals[control] = control.Text;
                    if (english) SetControlText(control, T(control.Text));
                };
                control.ControlAdded += delegate(object sender, ControlEventArgs args) { Bind(args.Control); };
            }
            SetControlText(control, english ? T(Originals[control]) : Originals[control]);
            var list = control as ListView;
            if (list != null)
                foreach (ColumnHeader column in list.Columns)
                {
                    if (!ColumnOriginals.ContainsKey(column)) ColumnOriginals[column] = column.Text;
                    column.Text = english ? T(ColumnOriginals[column]) : ColumnOriginals[column];
                }
            foreach (Control child in control.Controls) Bind(child);
            if (control is ComboBox) control.Refresh();
        }

        private static void SetControlText(Control control, string value)
        {
            // Never translate paths, usernames, search queries, or game version selections.
            if (control is TextBox || control is ComboBox || control is ListView || control is NumericUpDown) return;
            if (control.Text == value) return;
            changing = true;
            try { control.Text = value; } finally { changing = false; }
        }

        public static void RefreshAll()
        {
            foreach (Form form in Application.OpenForms)
            { BoundForms.Add(form); Bind(form); }
        }
    }

    internal static class LocalizedMessageBox
    {
        public static DialogResult Show(string text)
        { return MessageBox.Show(Localization.T(text)); }
        public static DialogResult Show(string text, string caption)
        { return MessageBox.Show(Localization.T(text), Localization.T(caption)); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        { return MessageBox.Show(Localization.T(text), Localization.T(caption), buttons, icon); }
        public static DialogResult Show(IWin32Window owner, string text)
        { return MessageBox.Show(owner, Localization.T(text)); }
        public static DialogResult Show(IWin32Window owner, string text, string caption)
        { return MessageBox.Show(owner, Localization.T(text), Localization.T(caption)); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        { return MessageBox.Show(owner, Localization.T(text), Localization.T(caption), buttons, icon); }
    }
}
