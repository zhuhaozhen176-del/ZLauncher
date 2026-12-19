# Z 启动器 · ZLauncher 1.6.0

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

这是源码仓库，不包含游戏、个人数据、编译产物或运行环境。尚未移植到 macOS。

1. 准备 PowerShell 7、Windows .NET Framework 4.x 的 64 位 C# 编译器和 WebView2 Runtime。从 Microsoft.Web.WebView2 SDK（本次使用 1.0.4370.26）将 .NET Framework 版 `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll` 和 x64 的 `WebView2Loader.dll` 放在仓库根目录。
2. 将 Windows x64 嵌入式 Python 3.13 解压到 `payload/python`。在 `python313._pth` 中保留原有路径，添加一行 `Lib\site-packages-313`，启用 `import site`。用系统 Python 3.13 在仓库根目录执行下列命令。

~~~powershell
python -m pip install -r requirements.txt --target payload/python/Lib/site-packages-313
./build.ps1
~~~

运行 `payload/Start-Launcher.bat`。发布前请在干净的构建目录执行 `./publish.ps1`，它会在仓库根目录写入 ZIP 和安装程序。不要把私人文件放进打包目录。联机测试 `testlan.py` 依赖特定测试实例，路径由环境变量 `ZLAUNCHER_TEST_INSTANCE` 指定。

本项目独立开发，与 Mojang 或 Microsoft 无官方关联。早期界面布局参考了龙腾猫跃的 Plain Craft Launcher（PCL）。
