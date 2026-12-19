"""Local mod metadata audit and explicitly requested Modrinth operations."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import sys
import tomllib
from urllib.parse import quote
import zipfile

import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from reliable_download import fetch, disk_precheck

API = "https://api.modrinth.com/v2"
HEADERS = {"User-Agent": "ZLauncher/1.4.0 (offline launcher; user-initiated Modrinth access)"}
BUILTIN = {"minecraft", "java", "fabricloader", "forge", "neoforge", "quilt_loader"}
SAFE_ID = re.compile(r"[a-zA-Z0-9_.-]{1,100}\Z")


def api_get(path, params=None):
    response = requests.get(API + path, params=params, headers=HEADERS, timeout=(15, 45))
    response.raise_for_status()
    if len(response.content) > 8 * 1024 * 1024:
        raise ValueError("模组服务返回的数据过大")
    return response.json()


def game_context(root, version):
    metadata = root / "versions" / version / (version + ".json")
    if not metadata.is_file():
        raise ValueError("找不到当前实例的版本元数据：" + version)
    data = json.loads(metadata.read_text(encoding="utf-8-sig"))
    base = data.get("clientVersion") or data.get("inheritsFrom") or version
    if base == version and not re.fullmatch(r"(?:1\.\d+(?:\.\d+)?|\d+\.\d+(?:\.\d+)?)", base):
        match = re.search(r"(?:1\.\d+(?:\.\d+)?|\d+\.\d+(?:\.\d+)?)", version)
        if match:
            base = match.group(0)
    lower = version.lower()
    libraries = json.dumps(data.get("libraries", []), ensure_ascii=False).lower()
    loader = ("neoforge" if "neoforge" in lower or "neoforged:neoforge" in libraries or "neoforged:forge" in libraries else
              "fabric" if "fabric" in lower or "fabric-loader" in libraries else
              "quilt" if "quilt" in lower or "quilt-loader" in libraries else
              "forge" if "forge" in lower or "minecraftforge:forge" in libraries else "vanilla")
    return base, loader


def read_mod(path):
    result = {"file": path.name, "path": str(path), "ids": [], "name": path.stem,
              "version": "", "loaders": [], "depends": [], "conflicts": [], "disabled": path.name.endswith(".disabled")}
    try:
        if path.stat().st_size > 512 * 1024 * 1024:
            raise ValueError("JAR 超过 512 MB 元数据扫描上限")
        with zipfile.ZipFile(path) as archive:
            fabric = "fabric.mod.json" in archive.namelist()
            if fabric:
                entry = archive.getinfo("fabric.mod.json")
                if entry.file_size > 2 * 1024 * 1024:
                    raise ValueError("Fabric 元数据过大")
                data = json.loads(archive.read(entry))
                result["loaders"].append("fabric")
                result["name"] = data.get("name") if isinstance(data.get("name"), str) else path.stem
                result["version"] = str(data.get("version", ""))
                mod_id = data.get("id")
                if isinstance(mod_id, str):
                    result["ids"].append(mod_id)
                for key, output in (("depends", "depends"), ("breaks", "conflicts"), ("conflicts", "conflicts")):
                    value = data.get(key) or {}
                    if isinstance(value, dict):
                        result[output].extend(k for k in value if isinstance(k, str))
            for filename, loader in (("META-INF/mods.toml", "forge"),
                                     ("META-INF/neoforge.mods.toml", "neoforge")):
                if filename not in archive.namelist():
                    continue
                entry = archive.getinfo(filename)
                if entry.file_size > 2 * 1024 * 1024:
                    raise ValueError("Forge 元数据过大")
                data = tomllib.loads(archive.read(entry).decode("utf-8-sig"))
                result["loaders"].append(loader)
                mods = data.get("mods") or []
                for item in mods:
                    if isinstance(item, dict) and isinstance(item.get("modId"), str):
                        result["ids"].append(item["modId"])
                        result["name"] = str(item.get("displayName") or result["name"])
                        result["version"] = str(item.get("version") or result["version"])
                deps = data.get("dependencies") or {}
                if isinstance(deps, dict):
                    for entries in deps.values():
                        if not isinstance(entries, list):
                            continue
                        for dep in entries:
                            if not isinstance(dep, dict) or not isinstance(dep.get("modId"), str):
                                continue
                            if dep.get("mandatory") is True or dep.get("type") == "required":
                                result["depends"].append(dep["modId"])
                            if dep.get("type") == "incompatible":
                                result["conflicts"].append(dep["modId"])
            if "quilt.mod.json" in archive.namelist():
                result["loaders"].append("quilt")
    except Exception as error:
        result["error"] = str(error)
    return result


def scan(root, game, version):
    base, loader = game_context(root, version)
    folder = game / "mods"
    files = sorted((p for p in folder.iterdir() if p.is_file() and
                    (p.name.lower().endswith(".jar") or p.name.lower().endswith(".jar.disabled"))),
                   key=lambda p: p.name.lower()) if folder.is_dir() else []
    if len(files) > 5000:
        raise ValueError("模组数量超过 5000 个扫描上限")
    mods = [read_mod(path) for path in files]
    active = [mod for mod in mods if not mod["disabled"]]
    id_map = {}
    for mod in active:
        for mod_id in mod["ids"]:
            id_map.setdefault(mod_id.lower(), []).append(mod["file"])
    issues = []
    for mod in active:
        if mod.get("error"):
            issues.append({"file": mod["file"], "kind": "元数据不可读", "detail": mod["error"]})
            continue
        if not mod["loaders"]:
            issues.append({"file": mod["file"], "kind": "无法识别", "detail": "JAR 未包含常见加载器元数据；请手动确认兼容性"})
        elif loader != "vanilla" and loader not in mod["loaders"] and not (
                loader == "neoforge" and "forge" in mod["loaders"]):
            issues.append({"file": mod["file"], "kind": "加载器不匹配", "detail": f"实例是 {loader}，文件声明 {', '.join(mod['loaders'])}"})
        for dep in mod["depends"]:
            if dep.lower() not in BUILTIN and dep.lower() not in id_map:
                issues.append({"file": mod["file"], "kind": "缺少依赖", "detail": dep})
        for conflict in mod["conflicts"]:
            if conflict.lower() in id_map:
                issues.append({"file": mod["file"], "kind": "冲突", "detail": conflict + " · " + ", ".join(id_map[conflict.lower()])})
    for mod_id, names in id_map.items():
        if len(names) > 1:
            issues.append({"file": ", ".join(names), "kind": "重复模组 ID", "detail": mod_id})
    if loader == "vanilla" and active:
        issues.append({"file": "实例", "kind": "未安装加载器", "detail": "当前版本无法加载这些模组"})
    return {"minecraft": base, "loader": loader, "mods": mods, "issues": issues}


def search(query, minecraft, loader):
    if loader not in ("fabric", "forge", "neoforge", "quilt"):
        raise ValueError("当前实例未安装受支持的模组加载器")
    facets = [["project_type:mod"], ["versions:" + minecraft], ["categories:" + loader]]
    data = api_get("/search", {"query": query[:100], "facets": json.dumps(facets), "limit": 30})
    return [{"id": item["project_id"], "title": item.get("title", ""),
             "description": item.get("description", "")[:180]}
            for item in data.get("hits", [])]


def latest_version(project, minecraft, loader):
    if not SAFE_ID.fullmatch(project):
        raise ValueError("项目 ID 不安全")
    rows = api_get("/project/" + quote(project) + "/version",
                   {"loaders": json.dumps([loader]), "game_versions": json.dumps([minecraft]),
                    "include_changelog": "false"})
    if not rows:
        raise ValueError(f"{project} 没有兼容 Minecraft {minecraft} / {loader} 的版本")
    return rows[0]


def updates(game, minecraft, loader):
    if loader == "vanilla":
        return []
    files = [p for p in (game / "mods").glob("*.jar") if p.is_file()]
    hashes = {}
    for path in files[:1000]:
        digest = hashlib.sha1()
        with path.open("rb") as source:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                digest.update(block)
        hashes[digest.hexdigest()] = path.name
    if not hashes:
        return []
    response = requests.post(API + "/version_files/update", headers=HEADERS,
                             json={"hashes": list(hashes), "algorithm": "sha1",
                                   "loaders": [loader], "game_versions": [minecraft]}, timeout=(15, 60))
    response.raise_for_status()
    result = []
    for digest, version in response.json().items():
        if digest not in hashes or not isinstance(version, dict):
            continue
        if not any(digest.lower() in (file.get("hashes") or {}).values() for file in version.get("files", [])):
            result.append({"file": hashes[digest], "project": version.get("project_id", ""),
                           "version": version.get("version_number", "")})
    return result


def known_projects(game):
    folder = game / "mods"
    hashes = []
    for path in list(folder.glob("*.jar"))[:1000] if folder.is_dir() else []:
        digest = hashlib.sha1()
        with path.open("rb") as source:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                digest.update(block)
        hashes.append(digest.hexdigest())
    if not hashes:
        return set()
    response = requests.post(API + "/version_files", headers=HEADERS,
                             json={"hashes": hashes, "algorithm": "sha1"}, timeout=(15, 60))
    response.raise_for_status()
    return {row.get("project_id", "").lower() for row in response.json().values()
            if isinstance(row, dict) and row.get("project_id")}


def install(project, root, game, version):
    minecraft, loader = game_context(root, version)
    current = scan(root, game, version)
    installed_ids = {mod_id.lower() for mod in current["mods"] if not mod["disabled"] for mod_id in mod["ids"]}
    if loader == "vanilla":
        raise ValueError("当前实例未安装模组加载器")
    folder = game / "mods"
    folder.mkdir(parents=True, exist_ok=True)
    existing_projects = known_projects(game)
    if project.lower() in existing_projects:
        raise ValueError("这个 Modrinth 项目已在当前实例中；请先检查更新，避免安装重复版本")
    pending = [(project, None)]
    seen = set()
    selected = []
    while pending:
        project_id, exact_version = pending.pop(0)
        if not SAFE_ID.fullmatch(project_id) or (exact_version and not SAFE_ID.fullmatch(exact_version)):
            raise ValueError("依赖项目 ID 或版本 ID 不安全")
        if (project_id, exact_version) in seen:
            continue
        if len(seen) >= 30:
            raise ValueError("依赖链超过 30 个项目，已停止自动安装")
        seen.add((project_id, exact_version))
        row = api_get("/version/" + quote(exact_version, safe="")) if exact_version else latest_version(project_id, minecraft, loader)
        if minecraft not in row.get("game_versions", []) or loader not in row.get("loaders", []):
            raise ValueError("依赖版本与当前实例不兼容：" + str(project_id))
        selected.append(row)
        for dep in row.get("dependencies", []):
            if dep.get("dependency_type") == "required":
                dep_project = dep.get("project_id")
                if dep_project and dep_project.lower() not in existing_projects and dep_project.lower() not in installed_ids:
                    pending.append((dep_project, dep.get("version_id")))
                elif not dep_project and dep.get("version_id"):
                    pending.append((dep["version_id"], dep["version_id"]))
                elif not dep_project:
                    raise ValueError("模组声明了无法自动定位的必需依赖：" + str(dep.get("file_name") or "未知文件"))
            elif dep.get("dependency_type") == "incompatible" and (dep.get("project_id") or "").lower() in existing_projects:
                raise ValueError("该模组声明了不兼容依赖，请手动核对：" + str(dep.get("project_id") or dep.get("version_id")))
    files = []
    cache = folder / ".zlauncher-cache" / project
    cache.mkdir(parents=True, exist_ok=True)
    for row in selected:
        choices = row.get("files") or []
        file = next((x for x in choices if x.get("primary")), choices[0] if choices else None)
        if not file or not isinstance(file.get("filename"), str) or not re.fullmatch(r"[\w.+ -]{1,180}\.jar", file["filename"]):
            raise ValueError("模组版本没有安全的 JAR 文件名")
        url = file.get("url", "")
        if not url.startswith("https://cdn.modrinth.com/"):
            raise ValueError("模组下载地址不是 Modrinth 官方 CDN")
        checksum = (file.get("hashes") or {}).get("sha512")
        if not checksum:
            raise ValueError("模组缺少 SHA-512 校验值")
        target = folder / file["filename"]
        if target.exists():
            raise FileExistsError("目标模组已存在，不会覆盖：" + target.name)
        files.append((url, target, cache / file["filename"], checksum, int(file.get("size") or 0)))
    disk_precheck(folder, 2 * sum(size for _, _, _, _, size in files) + 256 * 1024**2, "模组安装")
    completed = []
    for url, target, staged, checksum, size in files:
        fetch(url, staged, {"sha512": checksum}, expected_size=size if size else None,
              max_size=512 * 1024**2, headers=HEADERS)
    try:
        for _, target, staged, _, _ in files:
            if target.exists():
                raise FileExistsError("安装期间已出现同名模组，不会覆盖：" + target.name)
            with staged.open("rb") as source, target.open("xb") as output:
                shutil.copyfileobj(source, output, 1024 * 1024)
            completed.append(target.name)
    except BaseException:
        for name in completed:
            (folder / name).unlink(missing_ok=True)
        raise
    return {"installed": completed, "minecraft": minecraft, "loader": loader}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=("scan", "search", "updates", "install"))
    parser.add_argument("root", type=Path)
    parser.add_argument("game", type=Path)
    parser.add_argument("version")
    parser.add_argument("query", nargs="?", default="")
    args = parser.parse_args()
    try:
        minecraft, loader = game_context(args.root, args.version)
        result = (scan(args.root, args.game, args.version) if args.command == "scan" else
                  search(args.query, minecraft, loader) if args.command == "search" else
                  updates(args.game, minecraft, loader) if args.command == "updates" else
                  install(args.query, args.root, args.game, args.version))
        print("RESULT\t" + json.dumps(result, ensure_ascii=False), flush=True)
        return 0
    except Exception as error:
        print("ERROR\t" + str(error), flush=True)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
