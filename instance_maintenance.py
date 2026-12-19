"""Transactional instance copy/export/save backup and conservative file repair."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import sys
import tempfile
import uuid
import zipfile

import minecraft_launcher_lib

sys.path.insert(0, str(Path(__file__).resolve().parent))
from reliable_download import disk_precheck, minecraft_library_downloads
from install_mrpack import use_bundled_java_for_install

SKIP_EXPORT = {"saves", "logs", "crash-reports", "screenshots", "cache", "caches", "natives"}
RUNTIME_FOLDERS = {"versions", "libraries", "assets", "runtime"}


def no_link(path):
    if path.is_symlink() or (hasattr(path, "is_junction") and path.is_junction()):
        raise ValueError("实例包含符号链接或目录联接，已停止以避免复制到范围外：" + str(path))


def files_under(folder):
    if not folder.is_dir():
        return
    for base, dirs, files in os.walk(folder, followlinks=False):
        parent = Path(base)
        no_link(parent)
        for name in dirs:
            no_link(parent / name)
        for name in files:
            path = parent / name
            no_link(path)
            yield path


def instance_size(root, game):
    return sum(path.stat().st_size for path, _, _ in instance_entries(root, game))


def instance_entries(root, game):
    same = root.resolve() == game.resolve()
    nested = not same and root.resolve() in game.resolve().parents
    if same:
        for path in files_under(root):
            relative = path.relative_to(root)
            prefix = ".minecraft" if relative.parts[0].lower() in RUNTIME_FOLDERS else "instance"
            yield path, prefix, relative
    else:
        for path in files_under(root):
            relative = path.relative_to(root)
            if relative.parts[0].lower() in RUNTIME_FOLDERS:
                if nested and game.resolve() in path.resolve().parents:
                    inside = path.relative_to(game)
                    if len(inside.parts) != 1 or path.name not in (game.name + ".json", game.name + ".jar"):
                        continue
                yield path, ".minecraft", relative
        for path in files_under(game):
            if nested and path.parent == game and path.name in (game.name + ".json", game.name + ".jar"):
                continue
            yield path, "instance", path.relative_to(game)


def outside_sources(destination, root, game):
    target = destination.resolve()
    for source in (root.resolve(), game.resolve()):
        if target == source or source in target.parents:
            raise ValueError("输出位置不能位于当前游戏目录内")


def safe_relative(value):
    path = Path(value)
    if path.is_absolute() or not path.parts or any(part in (".", "..") or ":" in part for part in path.parts):
        raise ValueError("游戏清单包含不安全路径：" + str(value))
    return path


def copy_instance(root, game, version, parent, name):
    parent = parent.resolve()
    outside_sources(parent, root, game)
    parent.mkdir(parents=True, exist_ok=True)
    size = instance_size(root, game)
    disk_precheck(parent, size + 512 * 1024**2, "复制实例")
    token = uuid.uuid4().hex[:12]
    stage = parent / (".copy-" + token)
    final = parent / ("game-" + token)
    stage.mkdir()
    try:
        (stage / ".minecraft").mkdir()
        (stage / "game").mkdir()
        for path, prefix, relative in instance_entries(root, game):
            target = stage / (".minecraft" if prefix == ".minecraft" else "game") / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)
            if target.stat().st_size != path.stat().st_size:
                raise IOError("复制后文件大小不一致：" + str(relative))
        (stage / ".zlauncher-instance").write_text(version, encoding="utf-8")
        (stage / ".zlauncher-profile.json").write_text(
            json.dumps({"name": name, "version": version, "source": "复制实例"}, ensure_ascii=False), encoding="utf-8")
        stage.rename(final)
    except BaseException:
        shutil.rmtree(stage, ignore_errors=True)
        raise
    return {"name": name, "root": str(final / ".minecraft"),
            "gameDir": str(final / "game"), "version": version, "source": "复制实例"}


def export_instance(root, game, output):
    outside_sources(output, root, game)
    if output.exists():
        raise FileExistsError("目标 ZIP 已存在，不会覆盖")
    size = instance_size(root, game)
    disk_precheck(output.parent, min(size, 10 * 1024**3) + 256 * 1024**2, "导出整合包")
    partial = output.with_name(output.name + ".part")
    if partial.exists():
        raise FileExistsError("上次的导出临时文件仍在，请检查：" + str(partial))
    count = 0
    try:
        with zipfile.ZipFile(partial, "x", compression=zipfile.ZIP_DEFLATED, allowZip64=True) as archive:
            for path, prefix, relative in instance_entries(root, game):
                if prefix == "instance" and relative.parts[0].lower() in SKIP_EXPORT:
                    continue
                if prefix == ".minecraft" and "natives" in relative.parts:
                    continue
                archive.write(path, prefix + "/" + relative.as_posix())
                count += 1
        if output.exists():
            raise FileExistsError("导出期间目标 ZIP 已出现，不会覆盖")
        partial.rename(output)
    except BaseException:
        partial.unlink(missing_ok=True)
        raise
    return {"path": str(output), "files": count,
            "note": "默认不包含存档、日志、截图及缓存；存档请单独备份"}


def backup_saves(game, output):
    outside_sources(output, game, game)
    saves = game / "saves"
    if not saves.is_dir():
        raise ValueError("当前实例没有 saves 文件夹")
    if output.exists():
        raise FileExistsError("备份 ZIP 已存在，不会覆盖")
    files = list(files_under(saves))
    if not files:
        raise ValueError("存档文件夹为空")
    disk_precheck(output.parent, sum(p.stat().st_size for p in files) + 128 * 1024**2, "备份存档")
    partial = output.with_name(output.name + ".part")
    try:
        with zipfile.ZipFile(partial, "x", compression=zipfile.ZIP_DEFLATED, allowZip64=True) as archive:
            for path in files:
                archive.write(path, "saves/" + path.relative_to(saves).as_posix())
        partial.rename(output)
    except BaseException:
        partial.unlink(missing_ok=True)
        raise
    return {"path": str(output), "files": len(files)}


def base_version(root, version):
    path = root / "versions" / version / (version + ".json")
    if not path.is_file():
        return version
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    return data.get("clientVersion") or data.get("inheritsFrom") or version


def check(root, version):
    base = base_version(root, version)
    missing = []
    unresolved = []
    for version_id in dict.fromkeys((version, base)):
        folder = root / "versions" / version_id
        metadata = folder / (version_id + ".json")
        if not metadata.is_file():
            missing.append("versions/" + version_id + "/" + version_id + ".json")
            continue
        data = json.loads(metadata.read_text(encoding="utf-8-sig"))
        if not data.get("inheritsFrom") and not (folder / (version_id + ".jar")).is_file():
            missing.append("versions/" + version_id + "/" + version_id + ".jar")
        for lib in data.get("libraries", []):
            artifact = (lib.get("downloads") or {}).get("artifact") or {}
            relative = artifact.get("path")
            if relative and not (root / "libraries" / safe_relative(relative)).is_file():
                missing.append("libraries/" + relative)
        if version_id != base:
            continue
        index = data.get("assetIndex") or {}
        index_id = data.get("assets") or index.get("id")
        if index_id:
            safe_relative(index_id + ".json")
            index_path = root / "assets" / "indexes" / (index_id + ".json")
            if not index_path.is_file():
                missing.append("assets/indexes/" + index_id + ".json")
            else:
                objects = json.loads(index_path.read_text(encoding="utf-8")).get("objects", {})
                for item in objects.values():
                    digest = item.get("hash", "")
                    path = root / "assets" / "objects" / digest[:2] / digest
                    if len(digest) == 40 and (not path.is_file() or path.stat().st_size != item.get("size")):
                        missing.append("assets/objects/" + digest[:2] + "/" + digest)
    missing = sorted(set(missing))
    return {"base": base, "missing": missing[:300], "count": len(missing), "unresolved": unresolved,
            "note": "只检查游戏本体、依赖库与资源是否缺失；模组兼容性请使用模组管理。"}


def repair(root, version, library):
    result = check(root, version)
    if result["count"] == 0:
        return {"repaired": [], "unresolved": [], "note": "没有发现缺失文件"}
    base = result["base"]
    missing = result["missing"]
    expected = {}
    for version_id in dict.fromkeys((version, base)):
        metadata = root / "versions" / version_id / (version_id + ".json")
        if not metadata.is_file():
            continue
        data = json.loads(metadata.read_text(encoding="utf-8-sig"))
        client = (data.get("downloads") or {}).get("client") or {}
        if client.get("sha1"):
            expected["versions/" + version_id + "/" + version_id + ".jar"] = client["sha1"]
        for item in data.get("libraries", []):
            artifact = (item.get("downloads") or {}).get("artifact") or {}
            if artifact.get("path") and artifact.get("sha1"):
                expected["libraries/" + artifact["path"]] = artifact["sha1"]
    if result["count"] > len(missing):
        raise ValueError("缺失文件超过 300 个，请先检查游戏目录或重新导入完整游戏")
    sources = []
    for archive_path in library.glob("*.zip") if library.is_dir() else []:
        try:
            with zipfile.ZipFile(archive_path) as archive:
                name = ".minecraft/versions/" + base + "/" + base + ".json"
                if name in archive.namelist() and json.loads(archive.read(name)).get("id") == base:
                    sources.append(archive_path)
        except zipfile.BadZipFile:
            continue
    staged = None
    repaired = []
    try:
        if not sources:
            staged = tempfile.TemporaryDirectory(prefix="zlauncher-repair-", dir=root.parent)
            source_root = Path(staged.name)
            disk_precheck(source_root, 2 * 1024**3, "修复游戏文件")
            with use_bundled_java_for_install(minecraft_launcher_lib), minecraft_library_downloads(minecraft_launcher_lib):
                minecraft_launcher_lib.install.install_minecraft_version(base, str(source_root))
            print("已下载官方游戏文件，正在补齐缺失项…", flush=True)
        for relative in missing:
            path = safe_relative(relative)
            target = root / path
            if target.is_file():
                continue
            target.parent.mkdir(parents=True, exist_ok=True)
            filled = False
            for archive_path in sources:
                with zipfile.ZipFile(archive_path) as archive:
                    name = ".minecraft/" + path.as_posix()
                    if name in archive.namelist():
                        with archive.open(name) as source, target.open("xb") as destination:
                            shutil.copyfileobj(source, destination)
                        filled = True
                        break
            if not filled and staged:
                source = source_root / path
                if source.is_file():
                    shutil.copy2(source, target)
                    filled = True
            if filled:
                digest = expected.get(relative)
                if relative.startswith("assets/objects/") and len(path.name) == 40:
                    digest = path.name
                if digest:
                    state = hashlib.sha1()
                    with target.open("rb") as source:
                        for block in iter(lambda: source.read(1024 * 1024), b""):
                            state.update(block)
                    if state.hexdigest().lower() != digest.lower():
                        target.unlink()
                        continue
                repaired.append(relative)
    finally:
        if staged:
            staged.cleanup()
    after = check(root, version)
    return {"repaired": repaired, "unresolved": after["missing"],
            "note": "只补齐缺失的游戏文件，不改动模组、配置或存档"}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=("copy", "export", "backup", "check", "repair"))
    parser.add_argument("root", type=Path)
    parser.add_argument("game", type=Path)
    parser.add_argument("version")
    parser.add_argument("destination", type=Path)
    parser.add_argument("name", nargs="?", default="复制的游戏实例")
    args = parser.parse_args()
    try:
        if args.command == "copy":
            result = copy_instance(args.root, args.game, args.version, args.destination, args.name)
        elif args.command == "export":
            result = export_instance(args.root, args.game, args.destination)
        elif args.command == "backup":
            result = backup_saves(args.game, args.destination)
        elif args.command == "check":
            result = check(args.root, args.version)
        else:
            result = repair(args.root, args.version, args.destination)
        print("RESULT\t" + json.dumps(result, ensure_ascii=False), flush=True)
        return 0
    except Exception as error:
        print("ERROR\t" + str(error), flush=True)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
