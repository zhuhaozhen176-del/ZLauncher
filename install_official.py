"""Download an official Minecraft client into an isolated, reusable game ZIP.

The launcher itself never bundles Minecraft. This script runs only after the
user explicitly asks to load Mojang's version list or download one version.
"""

import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import threading
import time
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile

import requests
import minecraft_launcher_lib.install as installer
from minecraft_launcher_lib._helper import parse_rule_list, check_path_inside_minecraft_directory

sys.path.insert(0, str(Path(__file__).resolve().parent))
from reliable_download import fetch, disk_precheck


MANIFEST = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"
VERSION_RE = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]{0,99}\Z")
HEADERS = {"User-Agent": "ZLauncher/1.4.0 (local official version installer)"}


def emit(kind, message):
    print(kind + "\t" + str(message).replace("\n", " ").replace("\r", " "), flush=True)


def get_manifest():
    response = requests.get(MANIFEST, headers=HEADERS, timeout=30)
    response.raise_for_status()
    data = response.json()
    if not isinstance(data.get("versions"), list):
        raise ValueError("官方版本列表格式不正确")
    return data


def sha1_ok(path, expected):
    digest = hashlib.sha1()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    if digest.hexdigest().lower() != expected.lower():
        raise ValueError("SHA-1 校验失败：" + path.name)


def check_files(root, version, metadata):
    version_dir = root / "versions" / version
    client = metadata.get("downloads", {}).get("client")
    if not client or not client.get("sha1"):
        raise ValueError("该官方版本不提供可下载的客户端游戏 JAR")
    sha1_ok(version_dir / (version + ".jar"), client["sha1"])
    libraries = root / "libraries"
    if not any(libraries.rglob("*.jar")):
        raise ValueError("游戏依赖库不完整")
    for library in metadata.get("libraries", []):
        if "rules" in library and not parse_rule_list(library["rules"], {}):
            continue
        artifact = library.get("downloads", {}).get("artifact")
        if artifact and artifact.get("path") and artifact.get("sha1"):
            path = libraries / Path(artifact["path"])
            if not path.is_file():
                raise ValueError("缺少游戏依赖库：" + artifact["path"])
            sha1_ok(path, artifact["sha1"])
    asset_index = metadata.get("assetIndex")
    if not asset_index:
        raise ValueError("该旧版本没有现代资源索引，暂不支持创建完整离线 ZIP")
    index_name = metadata.get("assets") or asset_index.get("id")
    index_path = root / "assets" / "indexes" / (index_name + ".json")
    sha1_ok(index_path, asset_index["sha1"])
    objects = json.loads(index_path.read_text(encoding="utf-8")).get("objects", {})
    if not objects:
        raise ValueError("官方资源索引为空")
    for item in objects.values():
        digest = item["hash"]
        path = root / "assets" / "objects" / digest[:2] / digest
        if not path.is_file() or path.stat().st_size != item["size"]:
            raise ValueError("资源文件缺失或长度错误：" + digest)
        sha1_ok(path, digest)


def make_zip(root, destination):
    with ZipFile(destination, "x", allowZip64=True) as archive:
        for base in ("versions", "libraries", "assets"):
            folder = root / base
            if not folder.is_dir():
                raise ValueError("下载缺少 " + base + " 文件夹")
            for source in folder.rglob("*"):
                if not source.is_file() or "natives" in source.relative_to(root).parts:
                    continue
                relative = source.relative_to(root).as_posix()
                method = ZIP_STORED if source.suffix.lower() in (".jar", ".ogg", ".png", ".zip") else ZIP_DEFLATED
                archive.write(source, ".minecraft/" + relative, compress_type=method,
                              compresslevel=6 if method == ZIP_DEFLATED else None)


def download(version, library):
    if not VERSION_RE.fullmatch(version) or ".." in version or version.endswith("."):
        raise ValueError("官方版本 ID 包含不安全字符")
    library = Path(library).resolve()
    library.mkdir(parents=True, exist_ok=True)
    destination = library / ("minecraft-" + version + ".zip")
    if destination.exists():
        raise FileExistsError("已有该版本资源，请勿重复下载；若需重新下载，请先删除 game-library 中对应 ZIP。")
    manifest = get_manifest()
    entry = next((item for item in manifest["versions"] if item.get("id") == version), None)
    if entry is None:
        raise ValueError("官方版本列表中未找到 " + version)
    stage = library / (".official-" + version)
    marker = stage / ".zlauncher-download"
    if stage.exists() and (not marker.is_file() or marker.read_text(encoding="utf-8") != version):
        raise ValueError("下载缓存目录已存在但不属于这个版本，请手动检查：" + str(stage))
    stage.mkdir(exist_ok=True)
    marker.write_text(version, encoding="utf-8")
    try:
        root = stage / ".minecraft"
        root.mkdir(exist_ok=True)
        metadata_path = root / "versions" / version / (version + ".json")
        emit("STATUS", "正在读取版本文件及资源索引，检查磁盘空间…")
        fetch(entry["url"], metadata_path, {"sha1": entry["sha1"]}, max_size=4 * 1024 * 1024)
        metadata = json.loads(metadata_path.read_text(encoding="utf-8"))
        asset_index = metadata.get("assetIndex") or {}
        if not asset_index.get("url") or not asset_index.get("sha1"):
            raise ValueError("该版本没有可下载的现代资源索引。")
        index_name = metadata.get("assets") or asset_index.get("id")
        index_path = root / "assets" / "indexes" / (index_name + ".json")
        fetch(asset_index["url"], index_path, {"sha1": asset_index["sha1"]}, max_size=32 * 1024 * 1024)
        assets = json.loads(index_path.read_text(encoding="utf-8")).get("objects", {})
        total_assets = sum(item.get("size", 0) for item in assets.values())
        total_libraries = sum((item.get("downloads", {}).get("artifact") or {}).get("size", 0)
                              for item in metadata.get("libraries", []))
        client_size = (metadata.get("downloads", {}).get("client") or {}).get("size", 0)
        estimated = total_assets + total_libraries + client_size
        existing = sum(path.stat().st_size for path in root.rglob("*") if path.is_file())
        disk_precheck(library, max(512 * 1024**2, 2 * max(0, estimated - existing) + 256 * 1024**2),
                      "完整游戏下载与打包")
        status = ""
        maximum = 0
        last_report = 0.0

        def set_status(value):
            nonlocal status
            status = value
            emit("STATUS", value)

        def set_max(value):
            nonlocal maximum
            maximum = max(0, int(value))

        def set_progress(value):
            nonlocal last_report
            now = time.monotonic()
            if now - last_report >= 0.7 or int(value) >= maximum:
                emit("PROGRESS", status + " " + str(int(value)) + "/" + str(maximum))
                last_report = now

        # Z Launcher manages Java separately, so this resource ZIP contains no JRE.
        original_runtime = installer.install_jvm_runtime
        original_download = installer.download_file
        locks = {}
        locks_guard = threading.Lock()

        def resumable_download(url, path, callback=None, sha1=None, lzma_compressed=False,
                               session=None, minecraft_directory=None, overwrite=False):
            if minecraft_directory is not None:
                check_path_inside_minecraft_directory(minecraft_directory, path)
            if not sha1 or lzma_compressed:
                return original_download(url, path, callback=callback or {}, sha1=sha1,
                                         lzma_compressed=lzma_compressed, session=session,
                                         minecraft_directory=minecraft_directory, overwrite=overwrite)
            with locks_guard:
                lock = locks.setdefault(str(path), threading.Lock())
            with lock:
                if callback:
                    callback.get("setStatus", lambda _: None)("Download " + Path(path).name)
                fetch(url, Path(path), {"sha1": sha1}, session=session, headers=HEADERS)
            return True

        installer.install_jvm_runtime = lambda *args, **kwargs: None
        installer.download_file = resumable_download
        try:
            installer.do_version_install(version, str(root),
                                         {"setStatus": set_status, "setMax": set_max,
                                          "setProgress": set_progress},
                                         url=entry["url"], sha1=entry.get("sha1"))
        finally:
            installer.install_jvm_runtime = original_runtime
            installer.download_file = original_download
        sha1_ok(metadata_path, entry["sha1"])
        metadata = json.loads(metadata_path.read_text(encoding="utf-8"))
        emit("STATUS", "正在校验游戏文件和资源索引…")
        check_files(root, version, metadata)
        partial = stage / "package.zip"
        partial.unlink(missing_ok=True)
        emit("STATUS", "正在打包完整游戏 ZIP…")
        make_zip(root, partial)
        # The final name is published only after all downloads and checks pass.
        if destination.exists():
            raise FileExistsError("下载期间已出现同版本 ZIP；未覆盖现有文件。")
        os.rename(partial, destination)
    except BaseException:
        emit("STATUS", "下载未完成，已保留缓存；下次选择同版本会续传。")
        raise
    else:
        shutil.rmtree(stage)
    emit("RESULT", json.dumps({"path": str(destination), "version": version}, ensure_ascii=False))


def main():
    try:
        if len(sys.argv) == 2 and sys.argv[1] == "list":
            manifest = get_manifest()
            rows = [{"id": item.get("id", ""), "type": item.get("type", ""),
                     "releaseTime": item.get("releaseTime", "")}
                    for item in manifest["versions"]]
            emit("RESULT", json.dumps({"versions": rows}, ensure_ascii=False))
            return 0
        if len(sys.argv) == 4 and sys.argv[1] == "download":
            download(sys.argv[2], sys.argv[3])
            return 0
        raise ValueError("无效操作")
    except Exception as error:
        emit("ERROR", str(error))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
