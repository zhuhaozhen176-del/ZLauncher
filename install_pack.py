"""Unified, transactional import entry point for Z Launcher packs.

The UI selects an archive; this module identifies its content, not its file
extension. The format implementations remain independent of the UI.
"""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import sys
import uuid
import zipfile

# The bundled Windows Python runs with an isolated ._pth file. In that mode it
# does not automatically put this script's folder on sys.path, even though the
# sibling modules are shipped next to it in the portable launcher.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import install_mrpack
from reliable_download import disk_precheck, minecraft_library_downloads


MAX_MANIFEST_BYTES = 2 * 1024 * 1024
MAX_LOCAL_BYTES = 8 * 1024**3


def identify(archive: zipfile.ZipFile) -> tuple[str, str]:
    """Return (format, optional top-level folder) without trusting suffixes."""
    names = {item.filename for item in archive.infolist()}
    for prefix in ("", *sorted({name.split("/", 1)[0] + "/" for name in names
                                 if name.count("/") >= 1 and name.split("/", 1)[0]})):
        if prefix + "modrinth.index.json" in names:
            if prefix:
                raise ValueError("mrpack 清单必须位于压缩包根目录")
            return "mrpack", prefix
        if prefix + "manifest.json" in names:
            return "manifest", prefix
    raise ValueError("找不到 modrinth.index.json 或 manifest.json；这不是受支持的整合包")


def client_version(root: Path, version: str) -> str:
    path = root / "versions" / version / (version + ".json")
    if not path.is_file():
        raise ValueError("未找到所选游戏版本：" + version)
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    return data.get("clientVersion") or data.get("inheritsFrom") or (
        (match.group(0) if (match := re.search(r"(?<!\d)\d+\.\d+(?:\.\d+)?(?!\d)", version)) else version))


def install_required_game(root: Path, temporary: Path, minecraft: dict) -> str:
    """Install the game and declared loader for a self-contained local mod pack."""
    import minecraft_launcher_lib
    import launcher

    game_version = minecraft.get("version")
    if not isinstance(game_version, str) or not game_version:
        raise ValueError("整合包清单缺少 Minecraft 版本")
    loaders = minecraft.get("modLoaders") or []
    if not isinstance(loaders, list):
        raise ValueError("整合包的模组加载器信息无效")
    chosen = next((item for item in loaders if isinstance(item, dict) and item.get("primary")),
                  loaders[0] if loaders else None)
    loader_name = loader_version = None
    if chosen is not None:
        loader_id = chosen.get("id", "") if isinstance(chosen, dict) else ""
        match = re.fullmatch(r"(fabric|forge|neoforge|quilt)-(.+)", loader_id)
        if not match:
            raise ValueError("暂不支持清单中的模组加载器：" + str(loader_id))
        loader_name, loader_version = match.groups()

    print("安装 Minecraft " + game_version, flush=True)
    def status(message):
        if not message.startswith("Download ") or message in ("Download Assets", "Download Libraries"):
            print(message, flush=True)
    callback = {"setStatus": status}
    loader_temp = temporary / "installer-temp"
    with install_mrpack.use_instance_tempdir(loader_temp), \
            install_mrpack.use_bundled_java_for_install(minecraft_launcher_lib), \
            minecraft_library_downloads(minecraft_launcher_lib):
        install_mrpack.retry_network_install(
            lambda: minecraft_launcher_lib.install.install_minecraft_version(
                game_version, str(root), callback=callback), "Minecraft 安装")
        if loader_name:
            print(f"安装 {loader_name} {loader_version}", flush=True)
            major = launcher.selected_java_major(root, game_version)
            java = launcher.ensure_java(launcher.BASE, major)
            mod_loader = minecraft_launcher_lib.mod_loader.get_mod_loader(loader_name)
            launch_version = install_mrpack.retry_network_install(
                lambda: mod_loader.install(game_version, str(root), loader_version=loader_version,
                                           callback=callback, java=str(java)),
                loader_name + " 安装")
        else:
            launch_version = game_version
    shutil.rmtree(loader_temp)
    if not (root / "versions" / launch_version / (launch_version + ".json")).is_file():
        raise RuntimeError("安装后没有找到游戏版本文件：" + launch_version)
    return launch_version


def install_local_manifest(archive: zipfile.ZipFile, prefix: str, archive_path: Path,
                           instance_parent: Path, root: Path, version: str) -> dict:
    entry = archive.getinfo(prefix + "manifest.json")
    if entry.file_size > MAX_MANIFEST_BYTES:
        raise ValueError("整合包清单过大")
    manifest = json.loads(archive.read(entry))
    if not isinstance(manifest, dict):
        raise ValueError("整合包清单格式无效")
    files = manifest.get("files")
    if not isinstance(files, list):
        raise ValueError("整合包清单缺少 files 列表")
    if files:
        raise RuntimeError("这是需要在线下载资源的 CurseForge 整合包。标准 CurseForge API 需要官方开发者密钥；"
                           "当前启动器未获得密钥，无法安全完成导入，也不会创建缺模组的实例。")
    overrides = manifest.get("overrides")
    if not isinstance(overrides, str) or not re.fullmatch(r"[A-Za-z0-9_-]{1,64}", overrides):
        raise ValueError("整合包 overrides 目录名称无效")
    minecraft = manifest.get("minecraft")
    if not isinstance(minecraft, dict):
        raise ValueError("整合包缺少 Minecraft 信息")
    use_existing = root.is_dir() and bool(version)
    if use_existing:
        installed = client_version(root, version)
        required = minecraft.get("version")
        if required and installed != required:
            raise ValueError(f"整合包需要 Minecraft {required}，当前版本为 {installed}")
        version_json = (root / "versions" / version / (version + ".json")).read_text(encoding="utf-8-sig")
        for loader in minecraft.get("modLoaders") or []:
            loader_id = loader.get("id", "") if isinstance(loader, dict) else ""
            if loader_id.startswith("fabric-") and "net.fabricmc:fabric-loader:" + loader_id[7:] not in version_json:
                raise ValueError("整合包需要 " + loader_id + "，但所选版本没有对应 Fabric Loader")
    parent = root / "launcher-instances" if use_existing else instance_parent.resolve()
    parent.mkdir(parents=True, exist_ok=True)
    content_prefix = prefix + overrides + "/"
    override_total = sum(item.file_size for item in archive.infolist()
                         if item.filename.startswith(content_prefix) and not item.is_dir())
    disk_precheck(parent, max(1024**3, 2 * override_total + 512 * 1024**2), "整合包导入")
    token = hashlib.sha256((str(archive_path.resolve()) + ":" + str(archive_path.stat().st_size) +
                            ":" + str(archive_path.stat().st_mtime_ns)).encode()).hexdigest()[:16]
    temporary = parent / (".import-" + token)
    finished = parent / ("pack-" + uuid.uuid4().hex[:12])
    marker = temporary / ".zlauncher-download"
    if temporary.exists() and (not marker.is_file() or marker.read_text(encoding="utf-8") != token):
        raise ValueError("已有同名导入缓存但来源不匹配，请检查：" + str(temporary))
    temporary.mkdir(exist_ok=True)
    marker.write_text(token, encoding="utf-8")
    game = temporary if use_existing else temporary / "game"
    installed_root = root if use_existing else temporary / ".minecraft"
    name = manifest.get("name") or archive_path.stem
    release = manifest.get("version") or ""
    result_name = str(name) + (" · " + str(release) if release else "")
    if not use_existing:
        game.mkdir(exist_ok=True)
        installed_root.mkdir(exist_ok=True)
    try:
        total = 0
        copied = 0
        seen = set()
        for item in archive.infolist():
            if not item.filename.startswith(content_prefix):
                continue
            suffix = item.filename[len(content_prefix):]
            if not suffix or item.is_dir():
                continue
            if (item.external_attr >> 16) & 0xF000 == 0xA000:
                raise ValueError("整合包包含符号链接：" + item.filename)
            relative = install_mrpack.safe_relative(suffix)
            key = str(relative).lower()
            if key in seen:
                raise ValueError("整合包包含重名文件：" + suffix)
            seen.add(key)
            total += item.file_size
            if item.file_size > install_mrpack.MAX_FILE_BYTES or total > MAX_LOCAL_BYTES:
                raise ValueError("整合包超过安全大小上限")
            target = game / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(item) as source, target.open("wb") as output:
                shutil.copyfileobj(source, output, 1024 * 1024)
            copied += 1
        if not copied:
            raise ValueError("整合包的 overrides 文件夹为空")
        if not use_existing:
            try:
                version = install_required_game(installed_root, temporary, minecraft)
            except Exception as error:
                raise RuntimeError("整合包的模组和配置已找到，但压缩包未包含游戏本体；"
                                   "自动安装 Minecraft 或加载器失败：" + str(error)) from error
            (temporary / ".zlauncher-instance").write_text(version, encoding="utf-8")
            (temporary / ".zlauncher-profile.json").write_text(
                json.dumps({"name": result_name, "version": version, "source": "导入整合包"}, ensure_ascii=False),
                encoding="utf-8")
        temporary.rename(finished)
    except BaseException:
        print("导入未完成，已保留下载缓存；再次导入同一文件到同一目录可续传。", flush=True)
        raise
    return {"name": result_name,
            "root": str(root if use_existing else finished / ".minecraft"),
            "gameDir": str(finished if use_existing else finished / "game"), "version": version,
            "source": "导入整合包"}


def install(archive_path: Path, instance_parent: Path, root: Path, version: str) -> dict:
    with zipfile.ZipFile(archive_path) as archive:
        if len(archive.infolist()) > install_mrpack.MAX_ENTRIES:
            raise ValueError("整合包文件项过多")
        kind, prefix = identify(archive)
        if kind == "mrpack":
            return install_mrpack.install(archive_path, instance_parent)
        return install_local_manifest(archive, prefix, archive_path, instance_parent, root, version)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", type=Path)
    parser.add_argument("instance_parent", type=Path)
    parser.add_argument("root", type=Path)
    parser.add_argument("version")
    args = parser.parse_args()
    try:
        print("正在识别整合包格式", flush=True)
        result = install(args.archive, args.instance_parent, args.root, args.version)
        print("RESULT\t" + json.dumps(result, ensure_ascii=True), flush=True)
        return 0
    except Exception as error:
        print("ERROR\t" + str(error), flush=True)
        return 1


if __name__ == "__main__":
    sys.exit(main())
