"""Import isolated macOS instances, including ZLAN1 and Windows exports."""
import re
import shutil
import tempfile
import uuid
import zipfile
from pathlib import Path

import install_loader
import install_mrpack
import install_pack
import lan

LOADERS = ("", "fabric", "forge", "neoforge")


def profile(root, game, version, name, source):
    return dict(root=str(root), gameDir=str(game), version=version, name=name, source=source)


def create(parent, source, version, name, loader, loader_version, api, progress=None):
    if not re.fullmatch(r"\d+(?:\.\d+){1,2}", version):
        raise ValueError("请选择已安装的原版游戏 / Select a vanilla release")
    parent.mkdir(parents=True, exist_ok=True)
    if any(parent.resolve().is_relative_to((source / folder).resolve()) for folder in ("assets","libraries")):
        raise ValueError("请选择游戏资源目录之外的位置 / Choose a destination outside game resources")
    dest = parent / ("game-" + uuid.uuid4().hex[:12])
    with tempfile.TemporaryDirectory(dir=parent) as temp:
        stage = Path(temp) / "stage"
        root, game = stage / ".minecraft", stage / "game"
        game.mkdir(parents=True)
        if progress:
            progress.show(progress.tr("正在统计实例文件…", "Counting files…"))
        files = []
        for folder in ("assets", "libraries"):
            (root / folder).mkdir(parents=True)
            for path in lan.walk(source, source / folder):
                if progress:
                    progress.check()
                files.append(path)
        files.extend(source / "versions" / version / (version + suffix) for suffix in (".jar", ".json"))
        total = sum(p.stat().st_size for p in files)
        done = 0
        for path in files:
            if progress:
                progress.check()
            target = root / path.relative_to(source)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)
            done += path.stat().st_size
            if progress:
                label = progress.tr("复制游戏文件", "Copying game files")
                progress.show(f"{label} · {done / 1048576:.1f} / {total / 1048576:.1f} MB",
                              min(98, (80 if loader else 98) * done // max(1,total)), throttle=done!=total)
        if loader:
            if progress:
                progress.check()
                progress.show(progress.tr("正在安装加载器", "Installing loader") + f" · {loader} {loader_version}")
            version = install_loader.install(root, game, version, loader, loader_version, api)["version"]
        if progress:
            progress.commit()
        stage.rename(dest)
    return profile(dest / ".minecraft", dest / "game", version, name or version, loader or "Minecraft")


def import_zip(path, parent, room=None):
    parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(path) as archive:
        entries = archive.infolist()
        if len(entries) > 200000 or sum(i.file_size for i in entries) > lan.LIMIT:
            raise ValueError("整合包过大 / Archive too large")
        roots = {}
        for item in entries:
            m = re.fullmatch(r"(?:([^/]+(?:/[^/]+)*)/)?versions/([^/]+)/\2\.json", item.filename)
            if m:
                roots.setdefault(m[1] or "", []).append(lan.leaf(m[2]))
        if not roots and not room:
            return install_pack.install(path, parent, parent, "")
        if len(roots) != 1:
            raise ValueError("请选择仅含一个游戏根目录的 ZIP / Expected one game root")
        prefix, versions = next(iter(roots.items()))
        dest = parent / ("pack-" + uuid.uuid4().hex[:12])
        with tempfile.TemporaryDirectory(dir=parent) as tmp:
            stage = Path(tmp) / "stage"
            root, game = stage / ".minecraft", stage / "game"
            game.mkdir(parents=True)
            for item in entries:
                if item.is_dir():
                    continue
                if item.file_size > install_mrpack.MAX_FILE_BYTES or (item.external_attr >> 16) & 0xf000 == 0xa000:
                    raise ValueError("不支持的压缩包文件 / Unsupported entry")
                rel = install_mrpack.safe_relative(item.filename)
                if not rel.parts:
                    raise ValueError("Empty path")
                if rel.parts[0] == "instance":
                    target = game.joinpath(*rel.parts[1:])
                else:
                    if not rel.is_relative_to(Path(prefix)):
                        continue
                    child = rel.relative_to(Path(prefix))
                    if not child.parts:
                        continue
                    if child.parts[0] in ("versions", "assets", "libraries"):
                        target = root / child
                    elif child.parts[0] in lan.FOLDERS or child.parts[0] in ("saves", "options.txt"):
                        target = game / child
                    else:
                        continue
                target.parent.mkdir(parents=True, exist_ok=True)
                with archive.open(item) as src, target.open("xb") as output:
                    shutil.copyfileobj(src, output, lan.BLOCK)
            if room:
                version = room["version"]
                if version not in versions or lan.mods(game) != room["modhash"] or lan.base_version(root,version) != room["mc"]:
                    raise ValueError("联机包版本或模组不一致 / LAN pack mismatch")
            else:
                inherited = {launcher_data.get("inheritsFrom") for v in versions
                             for _, launcher_data in [next(lan.chain(root,v))]}
                candidates = [v for v in versions if v not in inherited]
                if len(candidates) != 1:
                    raise ValueError("无法确定主版本 / Multiple launch versions")
                version = candidates[0]
                isolated = root / "versions" / version
                for folder in (*lan.FOLDERS, "saves", "options.txt"):
                    if (isolated / folder).exists() and not (game / folder).exists():
                        (isolated / folder).rename(game / folder)
            list(lan.chain(root, version))
            stage.rename(dest)
        result = profile(dest / ".minecraft", dest / "game", version,
                         "LAN · " + room["player"] if room else path.stem, "LAN" if room else "ZIP")
        if room:
            result["digest"] = room["digest"]
        return result


def warnings(game):
    problems = []
    for jar in (game / "mods").glob("*.jar"):
        try:
            with zipfile.ZipFile(jar) as z:
                files = [n.lower() for n in z.namelist()]
                if any(n.endswith(".dll") for n in files) and not any(n.endswith((".dylib",".jnilib")) for n in files):
                    problems.append(jar.name + " (DLL)")
                elif re.search(r"voxy|sodium|vulkan|iris|unreal", jar.name, re.I):
                    problems.append(jar.name + " (GPU)")
        except zipfile.BadZipFile:
            problems.append(jar.name + " (JAR)")
    return problems
