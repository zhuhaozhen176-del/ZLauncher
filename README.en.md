# ZLauncher

## 1.8.0 · Launcher update preview

[Windows x64 installer](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.8.0-preview.1/ZLauncher-win-x64.exe) · [Release notes and available platforms](https://github.com/zhuhaozhen176-del/ZLauncher/releases/tag/v1.8.0-preview.1) · [Source](https://github.com/zhuhaozhen176-del/ZLauncher/tree/preview/1.8.0)

Install manually once. Startup checks GitHub for stable releases by default. Disable checks, include previews or pre-download in Settings. Installation requires confirmation and a matching signed manifest and SHA-256 digest. Checks contact GitHub without sending game paths or player accounts.

> The last Windows sign-in test received Minecraft HTTP 403. Sign-in after review is unconfirmed. Game launch requires ownership verification. Keep your previous installation and saves.

[Publishing signed updates](UPDATES.md)

**1.7.1 CF.1 · CurseForge import fix** — When fetching missing pack files, ZLauncher sends the developer key only to the official API. Downloads stop if third-party distribution permission cannot be confirmed. Older builds could send keys to the CDN. Do not configure a key on older builds. Rotate any key used to fetch missing files with them. Tests used simulated responses. Live API verification is pending.

[Download 1.7.1 for Windows x64](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.7.1-cf.1/ZLauncher-1.7.1-CurseForge-Fix-Windows.exe) · [Release notes](https://github.com/zhuhaozhen176-del/ZLauncher/releases/tag/v1.7.1-cf.1) · [User agreement and privacy notice](https://github.com/zhuhaozhen176-del/ZLauncher/blob/preview/1.7.1/Agreement.en.txt)

The preview notice and agreement v1.0 appear separately at startup. Review the agreement again under **Settings → Read agreement**. Email [1360292774@qq.com](mailto:1360292774@qq.com) for bug reports, suggestions, infringement notices or privacy concerns. Remove sensitive data before sending files.

[1.7.1 preview source](https://github.com/zhuhaozhen176-del/ZLauncher/tree/preview/1.7.1) · [Authentication and data handling](https://github.com/zhuhaozhen176-del/ZLauncher/blob/preview/1.7.1/ms_account.py) · [简体中文](README.md)

- Enter your password only on Microsoft's site in your system browser. ZLauncher contacts Microsoft, Xbox and Minecraft services to authenticate, check ownership and retrieve your game profile. Failed verification never falls back to an offline identity.
- After successful sign-in, choosing Remember stores a refresh token using Windows DPAPI for the current user or macOS Keychain. Decline on shared computers. Signing out of ZLauncher leaves browser and running game sessions active.
- Use trusted Java runtimes, instances and mods. Check logs and LAN packs for private information before sharing. This preview also adds world backups, restore and background downloads.
- The **1.6.5 downloads** in the archive section use offline nicknames and do not include Microsoft sign-in.

**[AI data use policy](AI-POLICY.md)** · We object to automated collection, indexing, or model training by Anthropic. Developers remain free to choose their tools, including Claude.

## Previous downloads · 1.6.5

[Windows x64 (.exe)](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.6.5/ZLauncher-1.6.5-Windows-Setup.exe) · [macOS Apple Silicon (.dmg)](https://github.com/zhuhaozhen176-del/ZLauncher/releases/download/v1.6.5/ZLauncher-1.6.5-macOS-AppleSilicon.dmg)

Windows Setup uses Simplified Chinese for Chinese display languages and English for all others. The launcher starts in the same language on first install. Updates preserve saved preferences. You can switch languages in the launcher after installation. This release does not include an Intel Mac installer.

> [!WARNING]
> **LAN play between Windows and macOS may fail.** In testing, a Mac could not find a room hosted on Windows, even when the host’s LAN IPv4 address was entered manually. Hosting on a Mac also produced a server connection error.
>
> Cross-platform LAN play is still experimental. The cause is unconfirmed.

1.6.5 lets you publish a running single-player world. Open to LAN, then enter the game port in ZLauncher. If discovery fails, search by the host LAN IPv4 address.

In 1.6.2, the official version list scrolls independently of the download button. On Mac, downloads and instance creation now show a progress dialog with file counts or copied data. Cancellation may wait for the current file or loader step.

[简体中文](README.md) · [Detailed guide and release history in Chinese](README-先读我.md)

ZLauncher is a third-party Minecraft Java Edition launcher for Windows x64. Download a game version once and reuse it across independent instances. Each instance can have its own mods, saves, memory limit and window size.

## Start playing

1. Load the official version list in the game library and download a version, or put a complete game ZIP in `game-library` and refresh.
2. Select a local version, optionally choose Fabric, Forge or NeoForge, and pick an installation folder. Installing loaders or fetching missing dependencies requires internet access.
3. Enter an offline nickname, select the instance and launch. ZLauncher checks the required Java version and downloads missing runtimes into `runtimes`. Offline profiles cannot join servers that require official authentication.

You can also import modpacks, manage mods and resource packs, back up saves and export crash logs. LAN play is experimental. The host opens a single-player world to LAN and keeps the launcher running. Guests should compare the verification code with the host before joining. Only share on trusted networks and check mod configurations for personal data first.

## Source map

| Files | Purpose |
| --- | --- |
| `ui.html`, `WebUi.cs` | Interface, interaction and WebView2 messaging |
| `Qidongqi.cs`, `InstanceLaunchSettings.cs` | Main window, instances and launch preferences |
| `launcher.py`, `java_runtime.py` | Launch arguments, Java selection and installation |
| `install_*.py`, `reliable_download.py` | Game, loader and modpack installation, download retries |
| `Lan.cs`, `lan.py` | Room discovery and LAN pack transfer |
| `Installer.cs` | Windows installation and updates |

## Build on Windows

This source repository excludes game files, personal data, binaries and runtimes. See the separate macOS preview below.

1. Install PowerShell 7, the 64-bit .NET Framework 4.x C# compiler and the WebView2 Runtime. From the Microsoft.Web.WebView2 SDK (tested with 1.0.4370.26), copy the .NET Framework builds of `Microsoft.Web.WebView2.Core.dll` and `Microsoft.Web.WebView2.WinForms.dll`, plus the x64 `WebView2Loader.dll`, into the repository root.
2. Extract embedded Python 3.13 for Windows x64 into `payload/python`. Keep the existing paths in `python313._pth`, add `Lib\site-packages-313` on its own line and enable `import site`. From the repository root, use a system installation of Python 3.13 to run the following commands.

~~~powershell
python -m pip install -r requirements.txt --target payload/python/Lib/site-packages-313
./build.ps1
~~~

Run `payload/Start-Launcher.bat`. To package a release, run `./publish.ps1` in a clean build directory. It writes ZIP files and the installer to the repository root. Keep personal files out of the staging directory. The LAN integration test in `testlan.py` expects a specific test instance supplied via the `ZLAUNCHER_TEST_INSTANCE` environment variable.

ZLauncher is an independent project unaffiliated with Mojang or Microsoft. Earlier layouts drew inspiration from Plain Craft Launcher (PCL) by 龙腾猫跃.

## macOS preview

Start a manual build under [Actions](../../actions/workflows/mac.yml). Select `macos-15-intel` for Intel or `macos-15` for Apple silicon. Each build runs on one machine for up to 10 minutes. Downloads expire after two days. Extract the ZIP, open the DMG and drag ZLauncher into Applications. This preview has no Developer ID signature or Apple notarization. macOS may block it.

In Library, fetch official releases and install a release from 1.18 onward. Return to Launch and enter a nickname. Alternatively, choose a trusted Mac game folder containing versions, assets and libraries. Use a new world for testing. Versions under the same root share saves. The default root is `~/Library/Application Support/ZLauncher/minecraft`. Windows native libraries cannot be reused directly.

In 1.6.2, select a local release and Fabric (optional Fabric API), Forge or NeoForge in Library. Pick a destination to create an isolated instance. Import trusted full ZIPs, Modrinth packs or self-contained manifest packs from Launch. Online manifests requiring a CurseForge key are still unsupported. DLL and rendering mod warnings are advisory.

Use LAN to host, then open a single-player world to LAN. Publish the game port manually if needed. Guests search, check the code, confirm trust and pick a destination to install and launch. Allow local network access. Java and platform libraries may need internet access. Exit the world to end play after stopping file sharing.

 For development, use Python 3.13, install `requirements-mac.txt` and run `python mac_launcher.py`. Run `python MacTests.py` for tests with a simulated Java process. These tests do not verify real gameplay.

## License

Original ZLauncher source code is available under the [Mozilla Public License 2.0](LICENSE). Third-party components retain their own licenses. See [component notices](ZLauncher-NOTICES.txt).
