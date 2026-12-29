# Z 启动器 · ZLauncher

## 1.8.0 · 启动器更新预览版

[Windows x64 安装包](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.8.0-preview.1/ZLauncher-win-x64.exe) · [发布说明及可用平台](https://github.com/zhuhaozhen176-del/ZLauncher/releases/tag/v1.8.0-preview.1) · [源代码](https://github.com/zhuhaozhen176-del/ZLauncher/tree/preview/1.8.0)

旧版用户需手动安装一次。此后启动时默认向 GitHub 检查正式版，可在设置中关闭检查、选择接收测试版或预下载。安装需要确认。仅接受适配系统、通过签名与 SHA-256 校验的更新。检查会向 GitHub 发起网络请求，不提交玩家账号或游戏目录。

> 上次 Windows 登录测试收到 Minecraft HTTP 403。尚未确认审核后的登录结果，无法验证游戏权益时不能进入游戏。请保留原安装和存档。

[更新发布说明](UPDATES.md)

**1.7.1 CF.1 · CurseForge 导入修复**　补齐整合包缺失文件时，启动器只向官方 API 发送开发者密钥。无法确认作者允许第三方分发时停止下载。旧版可能向 CDN 发送密钥，请勿在旧版配置密钥。若曾使用密钥补齐文件，建议轮换密钥。本次已通过模拟测试，尚未使用正式密钥联调。

[下载 1.7.1 Windows x64 预发行版](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.7.1-cf.1/ZLauncher-1.7.1-CurseForge-Fix-Windows.exe) · [更新说明](https://github.com/zhuhaozhen176-del/ZLauncher/releases/tag/v1.7.1-cf.1) · [用户协议与隐私说明](https://github.com/zhuhaozhen176-del/ZLauncher/blob/preview/1.7.1/Agreement.zh-CN.txt)

首次启动分别展示测试公告和用户协议 v1.0。可随时在**设置 → 查看协议**中重新阅读。Bug、改进意见、侵权告知及隐私反馈请发至 [1360292774@qq.com](mailto:1360292774@qq.com)，发送前请先移除敏感信息。

[查看 1.7.1 测试版源码](https://github.com/zhuhaozhen176-del/ZLauncher/tree/preview/1.7.1) · [登录与数据处理代码](https://github.com/zhuhaozhen176-del/ZLauncher/blob/preview/1.7.1/ms_account.py) · [English](README.en.md)

- 登录时只在系统浏览器中的微软页面输入密码。启动器向微软、Xbox 和 Minecraft 服务请求授权，验证游戏权益并获取玩家档案。验证失败时不会切换到离线身份。
- 登录成功后可选择记住账号。选择记住时，Windows 使用当前用户的 DPAPI 加密保存刷新令牌，macOS 使用钥匙串。共享电脑请选择不记住。退出启动器账号不会注销浏览器或正在运行的游戏。
- 仅运行可信的 Java、游戏实例和模组。分享诊断日志或联机包前请检查个人信息。测试版还增加了存档备份、恢复及后台下载。
- 历史下载区的 **1.6.5**，使用离线昵称，不含本次微软登录功能。

**[AI 数据使用声明](AI-POLICY.zh-CN.md)** · 我们反对 Anthropic 自动采集、索引源码或将其用于模型训练。开发者仍可自行选择工具，包括 Claude。

## 历史下载 · 1.6.5

[Windows x64 (.exe)](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.6.5/ZLauncher-1.6.5-Windows-Setup.exe) · [macOS Apple Silicon (.dmg)](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.6.5/ZLauncher-1.6.5-macOS-AppleSilicon.dmg)

Windows 安装器自动跟随系统显示语言。中文系统显示简体中文，其他系统显示英文。首次启动沿用安装器语言，更新会保留已保存的语言偏好。安装器没有语言选项，安装后可在启动器设置中切换。此版本暂不提供 Intel Mac 安装包。

> [!WARNING]
> **Windows 与 macOS 之间的局域网联机可能失败。** 测试中，Mac 有时无法发现 Windows 创建的房间，手动输入房主的局域网 IPv4 地址后也可能搜不到。由 Mac 创建房间时，也曾出现“服务器连接失败”的提示。
>
> 跨平台联机仍在测试中，具体原因尚未确认。

1.6.5 支持从正在运行的游戏发布局域网房间。进入单人世界，对局域网开放，在联机页填写游戏端口。搜索不到时可输入房主局域网 IPv4 再搜索。

1.6.2 修复了官方版本长列表的滚动范围。Mac 下载和创建实例时会弹出进度窗口，按阶段显示文件数或复制量。取消可能需要等待当前文件或加载器步骤结束。

[English](README.en.md) · [详细使用说明与版本记录](README-先读我.md)

Z 启动器是面向 Windows x64 的第三方 Minecraft Java 版启动器。把游戏资源和游戏实例分开管理，同一个版本下载一次，就能用来创建多个独立实例。每个实例可以有自己的模组、存档、内存和分辨率设置。

## 从资源库到游戏

1. 在游戏资源库加载官方版本列表并选择下载，或把完整游戏 ZIP 放进 `game-library` 后刷新。
2. 选中本地版本，按需选择 Fabric、Forge 或 NeoForge，指定安装目录并创建实例。首次安装加载器或补齐依赖需要联网。
3. 设置离线昵称，选中实例并启动。启动器按版本检查 Java，缺少时下载到 `runtimes`。离线身份不能加入要求正版验证的服务器。

也可以导入整合包、管理模组和资源包、备份存档或在崩溃后导出日志。局域网联机处于测试阶段。房主开放单人世界并保持启动器运行，好友核对校验码后加入。请仅在可信网络中分享，并先检查模组配置是否包含私人信息。

## 源码导航

| 文件 | 职责 |
| --- | --- |
| `ui.html`、`WebUi.cs` | 页面、交互和 WebView2 消息传递 |
| `Qidongqi.cs`、`InstanceLaunchSettings.cs` | 主窗口、实例和启动设置 |
| `launcher.py`、`java_runtime.py` | 组装启动参数、选择和部署 Java |
| `install_*.py`、`reliable_download.py` | 游戏、加载器、整合包安装与下载重试 |
| `Lan.cs`、`lan.py` | 局域网房间发现与联机包传输 |
| `Installer.cs` | Windows 安装和更新 |

## 构建 Windows 版

这是源码仓库，不包含游戏、个人数据、编译产物或运行环境。macOS 预览版使用独立入口，见下文。

1. 准备 PowerShell 7、Windows .NET Framework 4.x 的 64 位 C# 编译器和 WebView2 Runtime。从 Microsoft.Web.WebView2 SDK（本次使用 1.0.4370.26）将 .NET Framework 版 `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll` 和 x64 的 `WebView2Loader.dll` 放在仓库根目录。
2. 将 Windows x64 嵌入式 Python 3.13 解压到 `payload/python`。在 `python313._pth` 中保留原有路径，添加一行 `Lib\site-packages-313`，启用 `import site`。用系统 Python 3.13 在仓库根目录执行下列命令。

~~~powershell
python -m pip install -r requirements.txt --target payload/python/Lib/site-packages-313
./build.ps1
~~~

运行 `payload/Start-Launcher.bat`。发布前请在干净的构建目录执行 `./publish.ps1`，它会在仓库根目录写入 ZIP 和安装程序。不要把私人文件放进打包目录。联机测试 `testlan.py` 依赖特定测试实例，路径由环境变量 `ZLAUNCHER_TEST_INSTANCE` 指定。

本项目独立开发，与 Mojang 或 Microsoft 无官方关联。早期界面布局参考了龙腾猫跃的 Plain Craft Launcher（PCL）。

## macOS 预览版

从 [Actions](../../actions/workflows/mac.yml) 手动启动一次构建，Intel 选 `macos-15-intel`，Apple 芯片选 `macos-15`。每次只运行一台机器，最长 10 分钟，下载包保留 2 天。解压下载的 ZIP，打开 DMG，将 ZLauncher 拖入「应用程序」。测试版没有 Apple 开发者签名或公证，系统可能阻止打开。

在「资源库」获取官方列表，选择 1.18 及以上的正式版安装，完成后返回「启动」填写昵称。也可以浏览已有的可信 Mac 游戏目录，选择包含 versions、assets、libraries 的那一层。请先用新游戏测试，避免打开重要存档。默认目录为 `~/Library/Application Support/ZLauncher/minecraft`，同一游戏目录下的版本共享存档。Windows 的原生库不能直接用于 Mac。

1.6.2 在「资源库 → 本机资源」中提供 Fabric（可选 Fabric API）、Forge、NeoForge 版本选择。选择保存目录后创建独立实例。启动页可以导入完整 ZIP、Modrinth 包和本地自带文件的 manifest 包。需要 CurseForge 密钥的在线清单仍不支持。请仅导入可信来源。启动前会提示部分含 DLL 或渲染相关的模组，提示仅供参考。

房主在「联机」中创建并启动，在单人世界对局域网开放。若未识别端口可手动发布。好友搜索房间，核对校验码，信任后选择安装位置并自动启动。请允许局域网访问。首次部署可能需要联网下载 Java 和对应平台的官方库。停止共享后还需要退出世界。

开发环境使用 Python 3.13，安装 `requirements-mac.txt` 后运行 `python mac_launcher.py`。测试命令为 `python MacTests.py`，测试会模拟 Java 进程，不能替代实机进入世界测试。

## 许可证

ZLauncher 原创源代码采用 [Mozilla Public License 2.0](LICENSE)。第三方组件遵循各自的许可证，详见[组件说明](ZLauncher-NOTICES.txt)。
