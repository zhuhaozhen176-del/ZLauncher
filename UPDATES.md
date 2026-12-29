# 发布带签名的更新 / Publishing signed updates

1.8.0 起，只有带有效签名清单的安装包才能触发应用内更新。请从预发行分支或对应标签构建。公开仓库只保留验签公钥，不能通过上传一个普通 EXE 触发安装。

From 1.8.0, clients require an Ed25519-signed manifest for each platform. Build from the preview branch or its release tag. Keep signing material outside Git, build artifacts and CI logs.

1. 在 updater.py 中递增 BUILD，并同步 VERSION 与设置页版本。使用 vX.Y.Z 正式标签或 vX.Y.Z-preview.N 测试标签。测试版必须勾选 GitHub Pre-release。
   Increment BUILD on every build. Keep VERSION and the UI in sync. Mark preview tags as GitHub prereleases.
2. 先验证安装包，再按下表命名。仅对实际构建的平台签名。对照构建来源并确认散列值。
   Verify the binaries before signing. Use the exact filenames below.

| Platform | Installer | Manifest |
|---|---|---|
| win-x64 | ZLauncher-win-x64.exe | update-win-x64.json |
| mac-arm64 | ZLauncher-mac-arm64.dmg | update-mac-arm64.json |
| mac-x64 | ZLauncher-mac-x64.dmg | update-mac-x64.json |

3. 从受信任的本机环境运行 sign_update.py，参数依次为标签、平台、文件、中文说明和英文说明。脚本从标准输入读取 Base64 编码的 32 字节 Ed25519 种子。不要把种子放在命令行参数、仓库、聊天或日志里。私钥丢失后，已有客户端无法信任新密钥，需用户手动安装新版。
   Run sign_update.py in a trusted local environment with tag, platform, binary path, Chinese notes and English notes. Supply the Base64-encoded 32-byte signing seed through stdin only. Losing the key requires a manual migration.
4. 将各平台安装包和对应 JSON 作为同一 Release 的附件发布。同步 main 分支的 update-index.json 以便 GitHub API 限流时查询。保留当前正式版与测试版记录，按发布时间倒序排列。
   Publish installers and corresponding manifests in the same release. Refresh update-index.json on main for rate-limited users. Keep current stable and preview records, newest first.
5. 分别用旧构建和同构建检查更新，验证旧版能发现、当前版本不会重复提示。不要移动已发布的标签。
   Verify discovery from an older build and no repeat prompt on the current build. Never move published tags.
