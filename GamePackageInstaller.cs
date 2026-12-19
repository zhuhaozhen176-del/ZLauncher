using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace QidongqiPortable
{
    internal sealed class GamePackageInfo
    {
        public string ArchivePath;
        public List<string> Versions = new List<string>();
        public Dictionary<string, string> VersionParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Error;
        public long UncompressedBytes;
        public bool IsValid { get { return String.IsNullOrEmpty(Error); } }
    }

    internal sealed class InstalledGamePackage
    {
        public string Root;
        public string GameDirectory;
        public string Version;
    }

    internal static class GamePackageInstaller
    {
        private const long MaxUncompressedBytes = 20L * 1024 * 1024 * 1024;
        private const int MaxEntries = 200000;
        private const long MaxVersionJsonBytes = 2L * 1024 * 1024;

        public static GamePackageInfo Inspect(string archivePath)
        {
            var info = new GamePackageInfo { ArchivePath = archivePath };
            try
            {
                using (var archive = ZipFile.OpenRead(archivePath))
                {
                    var files = ValidateEntries(archive, info);
                    if (!files.Any(x => x.StartsWith(".minecraft/libraries/", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("缺少 .minecraft/libraries 文件。请放入完整游戏，而非单个 JAR。");
                    if (!files.Any(x => x.StartsWith(".minecraft/assets/indexes/", StringComparison.OrdinalIgnoreCase)) ||
                        !files.Any(x => x.StartsWith(".minecraft/assets/objects/", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("缺少完整的 assets/indexes 或 assets/objects。");

                    var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in archive.Entries)
                    {
                        var parts = entry.FullName.Split('/');
                        if (parts.Length != 4 || !parts[0].Equals(".minecraft", StringComparison.OrdinalIgnoreCase) ||
                            !parts[1].Equals("versions", StringComparison.OrdinalIgnoreCase) ||
                            !parts[3].Equals(parts[2] + ".json", StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.Length > MaxVersionJsonBytes)
                            throw new InvalidDataException("版本描述文件过大：" + entry.FullName);
                        Dictionary<string, object> data;
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                            data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                        if (data == null) throw new InvalidDataException("无效版本描述文件：" + entry.FullName);
                        var parent = data.ContainsKey("inheritsFrom") ? Convert.ToString(data["inheritsFrom"]) : "";
                        versions.Add(parts[2], parent);
                    }
                    if (versions.Count == 0) throw new InvalidDataException("缺少 .minecraft/versions/<版本>/<版本>.json。");
                    foreach (var pair in versions)
                        if (!String.IsNullOrEmpty(pair.Value) && !versions.ContainsKey(pair.Value))
                            throw new InvalidDataException("版本 " + pair.Key + " 缺少继承的原版 " + pair.Value + "。");
                    if (!files.Any(x => x.StartsWith(".minecraft/versions/", StringComparison.OrdinalIgnoreCase) &&
                        x.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("缺少游戏版本 JAR。");
                    foreach (var pair in versions)
                    {
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var current = pair.Key;
                        while (!String.IsNullOrEmpty(current))
                        {
                            if (!seen.Add(current)) throw new InvalidDataException("版本继承关系形成循环：" + pair.Key);
                            current = versions[current];
                        }
                    }
                    info.VersionParents = versions;
                    info.Versions.AddRange(versions.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                }
            }
            catch (Exception error) { info.Error = error.Message; }
            return info;
        }

        private static HashSet<string> ValidateEntries(ZipArchive archive, GamePackageInfo info)
        {
            if (archive.Entries.Count > MaxEntries) throw new InvalidDataException("ZIP 文件项超过 20 万个安全上限。");
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (String.IsNullOrEmpty(name) || name.StartsWith("/") || name.Contains("\\") || name.Contains(":") ||
                    name.Split('/').Length > 40 || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("ZIP 包含不安全路径：" + name);
                var parts = name.Split('/');
                foreach (var part in parts)
                {
                    var baseName = part.Split('.')[0];
                    if (part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
                        part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                        IsReservedWindowsName(baseName))
                        throw new InvalidDataException("ZIP 包含不安全路径：" + name);
                }
                if (!name.StartsWith(".minecraft/", StringComparison.OrdinalIgnoreCase) &&
                    !name.StartsWith("instance/", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals(".minecraft/", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("instance/", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("ZIP 根目录只能包含 .minecraft/ 和 instance/：" + name);
                if (name.EndsWith("/")) continue;
                if (!files.Add(name)) throw new InvalidDataException("ZIP 包含重名文件：" + name);
                info.UncompressedBytes = checked(info.UncompressedBytes + entry.Length);
                if (info.UncompressedBytes > MaxUncompressedBytes)
                    throw new InvalidDataException("解压后超过 20 GB 安全上限。");
            }
            return files;
        }

        private static bool IsReservedWindowsName(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            var upper = name.ToUpperInvariant();
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL") return true;
            if (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && upper[3] >= '1' && upper[3] <= '9') return true;
            return false;
        }

        public static InstalledGamePackage Install(string archivePath, string selectedVersion, string instancesDirectory,
            Func<string, string, string, string> installLoader = null, CancellationToken cancellationToken = default(CancellationToken),
            Action<long, long, string> progress = null)
        {
            var info = Inspect(archivePath);
            if (!info.IsValid) throw new InvalidDataException(info.Error);
            if (!info.Versions.Contains(selectedVersion, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("选择的版本不在这个游戏 ZIP 中。");
            var destination = Path.GetFullPath(instancesDirectory).TrimEnd(Path.DirectorySeparatorChar);
            var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(archivePath)).TrimEnd(Path.DirectorySeparatorChar);
            if (destination.Equals(sourceDirectory, StringComparison.OrdinalIgnoreCase) ||
                destination.StartsWith(sourceDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("实例不能保存在游戏 ZIP 资源库内；请选择其他文件夹。");
            instancesDirectory = destination;
            Directory.CreateDirectory(instancesDirectory);
            var driveRoot = Path.GetPathRoot(instancesDirectory);
            if (driveRoot.Length >= 2 && driveRoot[1] == ':')
            {
                var available = new DriveInfo(driveRoot).AvailableFreeSpace;
                if (available < info.UncompressedBytes + 512L * 1024 * 1024)
                    throw new IOException("实例所在磁盘剩余空间不足；至少需要解压容量再加 512 MB。");
            }
            var id = Guid.NewGuid().ToString("N").Substring(0, 12);
            var target = Path.Combine(instancesDirectory, "game-" + id);
            var temporary = Path.Combine(instancesDirectory, ".import-" + id);
            var root = Path.Combine(temporary, ".minecraft");
            var game = Path.Combine(temporary, "game");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(game);
            try
            {
                long copiedBytes = 0;
                int lastReport = Environment.TickCount - 1000;
                using (var archive = ZipFile.OpenRead(archivePath))
                {
                    ValidateEntries(archive, new GamePackageInfo());
                    foreach (var entry in archive.Entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var name = entry.FullName;
                        if (name.EndsWith("/")) continue;
                        if (name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                        string output;
                        if (name.StartsWith("instance/", StringComparison.OrdinalIgnoreCase))
                            output = Path.Combine(game, name.Substring("instance/".Length).Replace('/', Path.DirectorySeparatorChar));
                        else
                        {
                            var relative = name.Substring(".minecraft/".Length);
                            var first = relative.Split('/')[0];
                            if (first.StartsWith("launcher_", StringComparison.OrdinalIgnoreCase) ||
                                first.StartsWith("launcher-", StringComparison.OrdinalIgnoreCase)) continue;
                            var runtime = first.Equals("versions", StringComparison.OrdinalIgnoreCase) ||
                                first.Equals("libraries", StringComparison.OrdinalIgnoreCase) ||
                                first.Equals("assets", StringComparison.OrdinalIgnoreCase);
                            output = Path.Combine(runtime ? root : game, relative.Replace('/', Path.DirectorySeparatorChar));
                        }
                        var fullOutput = Path.GetFullPath(output);
                        var allowed = fullOutput.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                            StringComparison.OrdinalIgnoreCase) ? root : game;
                        if (!fullOutput.StartsWith(Path.GetFullPath(allowed).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                            StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP 路径越界：" + name);
                        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput));
                        using (var input = entry.Open())
                        using (var outputStream = new FileStream(fullOutput, FileMode.CreateNew, FileAccess.Write))
                        {
                            var buffer = new byte[1024 * 1024];
                            int length;
                            while ((length = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                outputStream.Write(buffer, 0, length);
                                copiedBytes += length;
                                if (progress != null && unchecked(Environment.TickCount - lastReport) >= 250)
                                {
                                    progress(copiedBytes, info.UncompressedBytes, "正在部署游戏文件：" +
                                        Path.GetFileName(fullOutput));
                                    lastReport = Environment.TickCount;
                                }
                            }
                        }
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (progress != null) progress(info.UncompressedBytes, info.UncompressedBytes,
                    installLoader == null ? "正在校验并完成实例…" : "正在安装模组加载器…");
                var finalVersion = installLoader == null ? selectedVersion : installLoader(root, game, selectedVersion);
                cancellationToken.ThrowIfCancellationRequested();
                if (String.IsNullOrWhiteSpace(finalVersion) ||
                    !File.Exists(Path.Combine(root, "versions", finalVersion, finalVersion + ".json")))
                    throw new InvalidDataException("加载器安装后没有生成有效的游戏版本。");
                File.WriteAllText(Path.Combine(temporary, ".zlauncher-instance"), finalVersion, Encoding.UTF8);
                Directory.Move(temporary, target);
                return new InstalledGamePackage { Root = Path.Combine(target, ".minecraft"),
                    GameDirectory = Path.Combine(target, "game"), Version = finalVersion };
            }
            catch
            {
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
                throw;
            }
        }
    }
}
