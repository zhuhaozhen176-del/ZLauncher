"""Install a Modrinth client pack into an isolated Z Launcher instance."""

from __future__ import annotations

import argparse
from contextlib import contextmanager
import hashlib
import http.client
import ipaddress
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import socket
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
import zipfile
from reliable_download import disk_precheck, minecraft_library_downloads


ALLOWED_HOSTS = {"cdn.modrinth.com", "github.com", "raw.githubusercontent.com", "gitlab.com",
                 "objects.githubusercontent.com", "release-assets.githubusercontent.com"}
MAX_INDEX = 4 * 1024 * 1024
MAX_ENTRIES = 20000
MAX_TOTAL_BYTES = 20 * 1024**3
MAX_FILE_BYTES = 2 * 1024**3
RESERVED = {"CON", "PRN", "AUX", "NUL", *(f"COM{i}" for i in range(1, 10)), *(f"LPT{i}" for i in range(1, 10))}
DOWNLOAD_ATTEMPTS = 3
MAX_EXTERNAL_LIST = 500
MAX_EXTERNAL_LIST_BYTES = 2 * 1024 * 1024
CURSEFORGE_CDN_HOSTS = {"edge.forgecdn.net", "mediafilez.forgecdn.net", "mediafiles.forgecdn.net"}
CURSEFORGE_PAGE = re.compile(
    r"https://www\.curseforge\.com/minecraft/(?:mc-mods|texture-packs|data-packs)/"
    r"(?P<slug>[a-z0-9-]+)/(?:download|files)/(?P<id>[1-9][0-9]{0,11})/?$", re.ASCII | re.IGNORECASE)


class HashMismatchError(ValueError):
    pass


def retryable_download_error(error: Exception) -> bool:
    if isinstance(error, urllib.error.HTTPError):
        return error.code in (408, 429, 500, 502, 503, 504)
    return isinstance(error, (HashMismatchError, urllib.error.URLError,
                              http.client.IncompleteRead, ConnectionError, TimeoutError, EOFError))


def safe_relative(value: str) -> Path:
    if not isinstance(value, str) or not value or "\\" in value or ":" in value or value.startswith("/"):
        raise ValueError(f"不安全的文件路径：{value!r}")
    parts = PurePosixPath(value).parts
    if len(parts) > 30 or any(
        p in ("", ".", "..") or p.endswith((".", " ")) or
        re.search(r'[<>"|?*\x00-\x1f]', p) or p.split(".")[0].upper() in RESERVED
        for p in parts
    ):
        raise ValueError(f"不安全的文件路径：{value!r}")
    return Path(*parts)


def validate_url(value: str) -> str:
    parsed = urllib.parse.urlsplit(value)
    if parsed.scheme != "https" or parsed.username or parsed.password or parsed.port not in (None, 443):
        raise ValueError(f"下载地址必须为安全的 HTTPS 地址：{value}")
    host = (parsed.hostname or "").lower()
    if host not in ALLOWED_HOSTS:
        raise ValueError(f"下载域名不在许可名单：{host}")
    return value


class RestrictedRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, msg, headers, newurl):
        validate_url(newurl)
        count = getattr(request, "_z_redirect_count", 0) + 1
        if count > 5:
            raise ValueError("下载重定向次数过多")
        result = super().redirect_request(request, fp, code, msg, headers, newurl)
        result._z_redirect_count = count
        return result


def validate_curseforge_cdn_url(value: str) -> str:
    if not isinstance(value, str) or re.search(r"[\x00-\x20\x7f\\#@]", value):
        raise ValueError("CurseForge 下载地址不安全")
    parsed = urllib.parse.urlsplit(value)
    if (parsed.scheme != "https" or parsed.username or parsed.password or
            parsed.port not in (None, 443) or (parsed.hostname or "").lower() not in CURSEFORGE_CDN_HOSTS or
            not re.fullmatch(r"/files/[0-9]+/[0-9]+/[^/]+", parsed.path)):
        raise ValueError("CurseForge 下载地址不安全")
    return value


class CurseForgeRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, msg, headers, newurl):
        validate_curseforge_cdn_url(newurl)
        verify_public_host(newurl)
        count = getattr(request, "_z_redirect_count", 0) + 1
        if count > 5:
            raise ValueError("CurseForge 下载重定向次数过多")
        result = super().redirect_request(request, fp, code, msg, headers, newurl)
        result._z_redirect_count = count
        return result


def verify_public_host(url: str) -> None:
    """Reject DNS answers that would turn an approved host into a local endpoint."""
    host = urllib.parse.urlsplit(url).hostname
    addresses = socket.getaddrinfo(host, 443, type=socket.SOCK_STREAM)
    if not addresses or any(not ipaddress.ip_address(item[4][0]).is_global for item in addresses):
        raise ValueError(f"下载域名解析到了非公网地址：{host}")


def parse_pack(archive: zipfile.ZipFile) -> dict:
    if len(archive.infolist()) > MAX_ENTRIES:
        raise ValueError("整合包文件项过多")
    index_entry = archive.getinfo("modrinth.index.json")
    if index_entry.file_size > MAX_INDEX:
        raise ValueError("mrpack 清单过大")
    index = json.loads(archive.read(index_entry))
    if index.get("formatVersion") != 1 or index.get("game") != "minecraft":
        raise ValueError("不支持的 mrpack 格式或游戏类型")
    dependencies = index.get("dependencies") or {}
    minecraft = dependencies.get("minecraft")
    if not isinstance(minecraft, str) or not re.fullmatch(r"[A-Za-z0-9._-]{1,64}", minecraft):
        raise ValueError("缺少有效的 Minecraft 版本")
    loaders = [x for x in ("fabric-loader", "forge", "neoforge", "quilt-loader") if x in dependencies]
    if len(loaders) > 1:
        raise ValueError("整合包同时指定了多个加载器")
    if loaders and not re.fullmatch(r"[A-Za-z0-9._+-]{1,64}", dependencies[loaders[0]]):
        raise ValueError("加载器版本无效")
    files = index.get("files")
    if not isinstance(files, list) or len(files) > MAX_ENTRIES:
        raise ValueError("mrpack 文件列表无效")
    seen = set()
    total = 0
    for item in files:
        if not isinstance(item, dict):
            raise ValueError("mrpack 文件项无效")
        relative = safe_relative(item.get("path"))
        key = str(relative).lower()
        if key in seen:
            raise ValueError("mrpack 包含重名下载文件：" + str(relative))
        seen.add(key)
        env = item.get("env") or {}
        client = env.get("client", "required")
        if client not in ("required", "optional", "unsupported"):
            raise ValueError("客户端文件环境标记无效")
        if client != "required":
            continue
        size = item.get("fileSize")
        if not isinstance(size, int) or not 0 <= size <= MAX_FILE_BYTES:
            raise ValueError("下载文件大小无效：" + str(relative))
        total += size
        if total > MAX_TOTAL_BYTES:
            raise ValueError("待下载内容超过 20 GB 安全上限")
        hashes = item.get("hashes") or {}
        if not ((isinstance(hashes.get("sha512"), str) and re.fullmatch(r"[0-9a-fA-F]{128}", hashes["sha512"])) or
                (isinstance(hashes.get("sha1"), str) and re.fullmatch(r"[0-9a-fA-F]{40}", hashes["sha1"]))):
            raise ValueError("下载文件缺少有效的 SHA-1/SHA-512 校验值：" + str(relative))
        urls = item.get("downloads")
        if not isinstance(urls, list) or not urls:
            raise ValueError("下载文件缺少地址：" + str(relative))
        for url in urls:
            validate_url(url)
    override_total = 0
    for entry in archive.infolist():
        if entry.filename == "modrinth.index.json":
            continue
        if not entry.filename.startswith(("overrides/", "client-overrides/", "server-overrides/")):
            raise ValueError("mrpack 含有未识别的根目录文件：" + entry.filename)
        if entry.is_dir():
            continue
        if (entry.external_attr >> 16) & 0xF000 == 0xA000:
            raise ValueError("mrpack 不允许符号链接")
        safe_relative(entry.filename)
        override_total += entry.file_size
        if entry.file_size > MAX_FILE_BYTES or override_total > MAX_TOTAL_BYTES:
            raise ValueError("覆盖文件超过安全大小限制")
    return index


def download_file(item: dict, game: Path, opener, retry_delay: float = 1.0) -> int:
    relative = safe_relative(item["path"])
    target = game / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    expected_size = item["fileSize"]
    # Some published mrpack indexes are off by a byte even though their
    # SHA-1/SHA-512 digest identifies the CDN file exactly. Permit a small,
    # bounded metadata discrepancy, never an unbounded download.
    size_slack = min(1024 * 1024, max(4096, expected_size // 100))
    download_limit = min(MAX_FILE_BYTES, expected_size + size_slack)
    hashes = item["hashes"]
    def valid(path: Path) -> bool:
        if not path.is_file():
            return False
        states = {name: hashlib.new(name) for name in ("sha1", "sha512") if name in hashes}
        with path.open("rb") as source:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                for state in states.values():
                    state.update(block)
        return all(state.hexdigest().lower() == hashes[name].lower() for name, state in states.items())
    if valid(target):
        return target.stat().st_size
    failures = []
    temporary = target.with_name(target.name + ".part")
    for url in item["downloads"]:
        for attempt in range(1, DOWNLOAD_ATTEMPTS + 1):
            try:
                verify_public_host(url)
                offset = temporary.stat().st_size if temporary.is_file() else 0
                if offset > download_limit:
                    temporary.unlink()
                    offset = 0
                count = offset
                headers = {"User-Agent": "ZLauncher/1.4.0"}
                if offset:
                    headers["Range"] = f"bytes={offset}-"
                if attempt > 1:
                    headers.update({"Cache-Control": "no-cache", "Pragma": "no-cache"})
                with opener.open(urllib.request.Request(url, headers=headers), timeout=30) as response:
                    validate_url(response.url)
                    verify_public_host(response.url)
                    content_range = response.headers.get("Content-Range", "")
                    append = offset > 0 and response.status == 206 and content_range.startswith(f"bytes {offset}-")
                    if not append:
                        count = 0
                    with temporary.open("ab" if append else "wb") as output:
                        while chunk := response.read(1024 * 1024):
                            count += len(chunk)
                            if count > download_limit:
                                raise ValueError(f"下载大小超出安全允许范围（清单 {expected_size} 字节，已下载 {count} 字节）")
                            output.write(chunk)
                if not valid(temporary):
                    temporary.unlink(missing_ok=True)
                    raise HashMismatchError("SHA-1/SHA-512 校验失败")
                if count != expected_size:
                    print(f"提示：{relative} 清单大小 {expected_size} 字节，实际 {count} 字节；哈希校验通过，继续安装", flush=True)
                temporary.replace(target)
                return count
            except Exception as error:
                failures.append(str(error))
                if attempt < DOWNLOAD_ATTEMPTS and retryable_download_error(error):
                    print(f"{relative} 下载中断，准备续传（{attempt + 1}/{DOWNLOAD_ATTEMPTS}）：{error}", flush=True)
                    time.sleep(retry_delay * attempt)
                    continue
                break
    raise RuntimeError(f"下载 {relative} 失败：" + "；".join(failures))


def apply_overrides(archive: zipfile.ZipFile, game: Path) -> None:
    for prefix in ("overrides/", "client-overrides/"):
        for entry in archive.infolist():
            if not entry.filename.startswith(prefix) or entry.is_dir():
                continue
            relative = safe_relative(entry.filename[len(prefix):])
            destination = game / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(entry) as source, destination.open("wb") as target:
                shutil.copyfileobj(source, target, 1024 * 1024)


def external_curseforge_files(game: Path) -> list[tuple[Path, str]]:
    """Read the pack's own Missing Mods Checker list, if present.

    This is an extension to mrpack, not a standard part of its manifest. Only
    literal filenames and official CurseForge file pages are accepted.
    """
    config = game / "config" / "missing_mods_checker.json"
    if not config.is_file():
        return []
    if config.stat().st_size > MAX_EXTERNAL_LIST_BYTES:
        raise ValueError("额外模组清单过大")
    entries = json.loads(config.read_text(encoding="utf-8-sig"))
    if not isinstance(entries, list) or len(entries) > MAX_EXTERNAL_LIST:
        raise ValueError("额外模组清单格式无效")
    result = []
    seen = set()
    for entry in entries:
        if not isinstance(entry, dict):
            raise ValueError("额外模组清单包含无效条目")
        folder, filename, page = entry.get("destination"), entry.get("pattern"), entry.get("url")
        if folder not in ("mods", "resourcepacks", "datapacks") or not isinstance(filename, str):
            raise ValueError("额外模组清单的目录或文件名无效")
        relative = safe_relative(filename)
        if len(relative.parts) != 1 or relative.suffix.lower() not in (".jar", ".zip"):
            raise ValueError("额外模组文件名无效：" + filename)
        if not isinstance(page, str) or not CURSEFORGE_PAGE.fullmatch(page):
            raise ValueError("额外模组不是受支持的 CurseForge 文件页：" + str(page))
        target = Path(folder) / relative
        if str(target).lower() in seen:
            raise ValueError("额外模组清单含有重复文件：" + str(target))
        seen.add(str(target).lower())
        existing = game / target
        if existing.exists():
            if not zipfile.is_zipfile(existing):
                raise ValueError("整合包中已有损坏的文件：" + str(target))
            continue
        result.append((target, page))
    return result


class NoApiRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, msg, headers, newurl):
        raise ValueError("拒绝 CurseForge API 重定向")


def curseforge_metadata(opener, key, ids, *, files):
    # Neither the endpoint nor the request headers come from the pack.
    endpoint, field = ("mods/files", "fileIds") if files else ("mods", "modIds")
    url = "https://api.curseforge.com/v1/" + endpoint
    body = json.dumps({field: sorted(set(ids))}).encode()
    for attempt in range(1, DOWNLOAD_ATTEMPTS + 1):
        try:
            verify_public_host(url)
            request = urllib.request.Request(url, data=body, headers={
                "Content-Type": "application/json", "Accept": "application/json",
                "User-Agent": "ZLauncher/1.8.0"})
            request.add_unredirected_header("x-api-key", key)
            with opener.open(request, timeout=30) as response:
                if response.url != url or response.status != 200:
                    raise ValueError
                raw = response.read(MAX_INDEX + 1)
            if len(raw) > MAX_INDEX:
                raise ValueError
            data = json.loads(raw)["data"]
            if not isinstance(data, list) or len(data) > len(ids):
                raise ValueError
            records = {}
            for record in data:
                ident = record["id"]
                if type(ident) is not int or ident not in ids or ident in records:
                    raise ValueError
                records[ident] = record
            return records
        except Exception as error:
            if attempt == DOWNLOAD_ATTEMPTS or not retryable_download_error(error):
                status = f" (HTTP {error.code})" if isinstance(error, urllib.error.HTTPError) else ""
                raise RuntimeError("CurseForge 官方 API 查询失败" + status +
                                   "，未获取下载许可。请检查网络和应用授权。") from None
        time.sleep(attempt)


def resolve_curseforge_files(external):
    key = os.environ.get("ZLAUNCHER_CURSEFORGE_API_KEY", "").strip()
    if not re.fullmatch(r"[!-~]+", key):
        raise RuntimeError("未配置有效的 CurseForge 开发者密钥，无法自动补齐文件。请使用已包含所需文件的整合包。")
    api = urllib.request.build_opener(NoApiRedirect())
    resolved = []
    for offset in range(0, len(external), 40):
        batch = external[offset:offset + 40]
        pages = [CURSEFORGE_PAGE.fullmatch(page) for _, page in batch]
        ids = [int(match["id"]) for match in pages]
        files = curseforge_metadata(api, key, ids, files=True)
        mods = {item.get("modId") for item in files.values()
                if type(item.get("modId")) is int and item["modId"] > 0}
        projects = curseforge_metadata(api, key, mods, files=False) if mods else {}
        for (relative, page), match, ident in zip(batch, pages, ids):
            item = files.get(ident, {})
            mod_id = item.get("modId")
            project = projects.get(mod_id, {}) if type(mod_id) is int else {}
            if (project.get("gameId") != 432 or item.get("gameId") != 432 or
                    project.get("slug") != match["slug"].lower() or item.get("fileName") != relative.name or
                    project.get("isAvailable") is not True or item.get("isAvailable") is not True or
                    project.get("allowModDistribution") is not True or not item.get("downloadUrl")):
                raise RuntimeError(f"无法确认 {relative} 的文件信息或第三方分发许可，已停止自动下载。请查看官方页面：{page}")
            size = item.get("fileLength")
            hashes = item.get("hashes")
            sha1 = next((h.get("value") for h in hashes if isinstance(h, dict) and h.get("algo") == 1),
                        None) if isinstance(hashes, list) else None
            if (type(size) is not int or not 0 < size <= MAX_FILE_BYTES or
                    not isinstance(sha1, str) or not re.fullmatch("[0-9a-fA-F]{40}", sha1)):
                raise RuntimeError(f"CurseForge 文件大小或校验信息无效：{relative}")
            resolved.append((relative, validate_curseforge_cdn_url(item["downloadUrl"]), size, sha1.lower()))
    return resolved


def download_curseforge_file(relative: Path, url: str, size: int, sha1: str, game: Path, opener,
                             retry_delay: float = 1.0) -> int:
    validate_curseforge_cdn_url(url)
    target = game / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    for attempt in range(1, DOWNLOAD_ATTEMPTS + 1):
        temporary = target.with_name(target.name + ".part")
        try:
            verify_public_host(url)
            headers = {"User-Agent": "ZLauncher/1.8.0"}
            digest = hashlib.sha1()
            if attempt > 1:
                headers.update({"Cache-Control": "no-cache", "Pragma": "no-cache"})
            with opener.open(urllib.request.Request(url, headers=headers), timeout=30) as response, temporary.open("wb") as output:
                validate_curseforge_cdn_url(response.url)
                verify_public_host(response.url)
                count = 0
                while chunk := response.read(1024 * 1024):
                    count += len(chunk)
                    if count > size:
                        raise HashMismatchError("文件超过官方声明大小")
                    digest.update(chunk)
                    output.write(chunk)
            if count != size or digest.hexdigest() != sha1:
                raise HashMismatchError("文件与官方校验信息不符")
            if not zipfile.is_zipfile(temporary):
                raise ValueError("下载结果不是完整的 JAR/ZIP 文件")
            with zipfile.ZipFile(temporary) as jar:
                if jar.testzip() is not None:
                    raise ValueError("下载文件的 ZIP/JAR 校验失败")
            temporary.replace(target)
            return count
        except urllib.error.HTTPError as error:
            temporary.unlink(missing_ok=True)
            if attempt == DOWNLOAD_ATTEMPTS or not retryable_download_error(error):
                raise RuntimeError(f"CurseForge 下载 {relative} 失败：HTTP {error.code}") from None
        except Exception as error:
            temporary.unlink(missing_ok=True)
            if attempt == DOWNLOAD_ATTEMPTS or not retryable_download_error(error):
                reason = "文件校验失败" if isinstance(error, HashMismatchError) else "连接中断、地址无效或文件异常"
                raise RuntimeError(f"CurseForge 下载 {relative} 失败：{reason}") from None
        time.sleep(retry_delay * attempt)
    raise RuntimeError("CurseForge 下载失败：" + str(relative))


@contextmanager
def use_bundled_java_for_install(minecraft_launcher_lib):
    """The launcher bundles Java; skip the library's redundant Mojang JRE download."""
    original = minecraft_launcher_lib.install.install_jvm_runtime
    minecraft_launcher_lib.install.install_jvm_runtime = lambda *args, **kwargs: None
    try:
        yield
    finally:
        minecraft_launcher_lib.install.install_jvm_runtime = original


@contextmanager
def use_instance_tempdir(folder: Path):
    """Keep loader subprocess scratch files beside the instance, not in a locked system Temp."""
    previous = tempfile.tempdir
    folder.mkdir(exist_ok=True)
    tempfile.tempdir = str(folder)
    try:
        yield
    finally:
        tempfile.tempdir = previous


def retry_network_install(action, label: str, attempts: int = 3, delay: float = 2.0):
    """Retry interrupted launcher-library downloads in the same staging folder."""
    import requests
    for attempt in range(1, attempts + 1):
        try:
            return action()
        except (requests.exceptions.RequestException, urllib.error.URLError,
                ConnectionError, TimeoutError) as error:
            if attempt == attempts:
                raise
            print(f"{label}网络中断（{attempt}/{attempts}）：{error}；即将重试", flush=True)
            time.sleep(delay * attempt)


def install(archive_path: Path, parent: Path) -> dict:
    with zipfile.ZipFile(archive_path) as archive:
        index = parse_pack(archive)
        dependencies = index["dependencies"]
        title = index.get("name") or archive_path.stem
        version_id = index.get("versionId") or ""
        parent = parent.resolve()
        parent.mkdir(parents=True, exist_ok=True)
        fingerprint = hashlib.sha256((str(archive_path.resolve()) + ":" +
            str(archive_path.stat().st_size) + ":" + str(archive_path.stat().st_mtime_ns)).encode()).hexdigest()[:16]
        temporary = parent / (".mrpack-" + fingerprint)
        finished = parent / ("pack-" + uuid.uuid4().hex[:12])
        root, game = temporary / ".minecraft", temporary / "game"
        marker = temporary / ".zlauncher-download"
        if temporary.exists() and (not marker.is_file() or marker.read_text(encoding="utf-8") != fingerprint):
            raise ValueError("已有同名导入缓存但来源不匹配，请检查：" + str(temporary))
        required = [x for x in index["files"] if (x.get("env") or {}).get("client", "required") == "required"]
        estimated = sum(item["fileSize"] for item in required) + sum(
            entry.file_size for entry in archive.infolist() if entry.filename.startswith(("overrides/", "client-overrides/")))
        disk_precheck(parent, max(1024**3, 2 * estimated + 512 * 1024**2), "整合包导入")
        root.mkdir(parents=True, exist_ok=True)
        game.mkdir(exist_ok=True)
        marker.write_text(fingerprint, encoding="utf-8")
        try:
            opener = urllib.request.build_opener(RestrictedRedirect())
            actual_total = 0
            for number, item in enumerate(required, 1):
                print(f"下载模组与资源 {number}/{len(required)}：{item['path']}", flush=True)
                actual_total += download_file(item, game, opener)
                if actual_total > MAX_TOTAL_BYTES:
                    raise ValueError("实际下载内容超过 20 GB 安全上限")
            print("应用整合包配置文件", flush=True)
            apply_overrides(archive, game)
            external = external_curseforge_files(game)
            if external:
                print(f"整合包另有 {len(external)} 个 CurseForge 文件，正在补齐", flush=True)
                cf_opener = urllib.request.build_opener(CurseForgeRedirect())
                resolved = resolve_curseforge_files(external)
                if actual_total + sum(entry[2] for entry in resolved) > MAX_TOTAL_BYTES:
                    raise ValueError("实际下载内容超过 20 GB 安全上限")
                for number, (relative, url, size, sha1) in enumerate(resolved, 1):
                    print(f"下载 CurseForge 文件 {number}/{len(external)}：{relative}", flush=True)
                    actual_total += download_curseforge_file(relative, url, size, sha1, game, cf_opener)
                    if actual_total > MAX_TOTAL_BYTES:
                        raise ValueError("实际下载内容超过 20 GB 安全上限")
            import minecraft_launcher_lib
            minecraft = dependencies["minecraft"]
            print("安装 Minecraft " + minecraft, flush=True)
            def status(message):
                if not message.startswith("Download ") or message in ("Download Assets", "Download Libraries"):
                    print(message, flush=True)
            callback = {"setStatus": status}
            loader_temp = temporary / "installer-temp"
            with use_instance_tempdir(loader_temp), use_bundled_java_for_install(minecraft_launcher_lib), minecraft_library_downloads(minecraft_launcher_lib):
                retry_network_install(
                    lambda: minecraft_launcher_lib.install.install_minecraft_version(
                        minecraft, str(root), callback=callback), "Minecraft 安装")
                loader_ids = {"fabric-loader": "fabric", "forge": "forge",
                              "neoforge": "neoforge", "quilt-loader": "quilt"}
                requested = next((key for key in loader_ids if key in dependencies), None)
                if requested:
                    loader_version = dependencies[requested]
                    print(f"安装 {loader_ids[requested]} {loader_version}", flush=True)
                    sys.path.insert(0, str(Path(__file__).resolve().parent))
                    import launcher
                    java = launcher.resolve_java(root, minecraft)
                    mod_loader = minecraft_launcher_lib.mod_loader.get_mod_loader(loader_ids[requested])
                    launch_version = retry_network_install(
                        lambda: mod_loader.install(minecraft, str(root), loader_version=loader_version,
                                                   callback=callback, java=str(java)),
                        loader_ids[requested] + " 安装")
                else:
                    launch_version = minecraft
            shutil.rmtree(loader_temp)
            version_json = root / "versions" / launch_version / (launch_version + ".json")
            if not version_json.is_file():
                raise RuntimeError("安装后没有找到游戏版本文件：" + launch_version)
            (temporary / ".zlauncher-instance").write_text("mrpack\n", encoding="utf-8")
            (temporary / ".zlauncher-profile.json").write_text(
                json.dumps({"name": title + (" · " + version_id if version_id else ""),
                            "version": launch_version, "source": "Modrinth 整合包"}, ensure_ascii=False),
                encoding="utf-8")
            temporary.rename(finished)
            return {"name": title + (" · " + version_id if version_id else ""),
                    "root": str(finished / ".minecraft"), "gameDir": str(finished / "game"),
                    "version": launch_version, "source": "Modrinth 整合包"}
        except BaseException:
            print("导入未完成，已保留下载缓存；再次导入同一文件到同一目录可续传。", flush=True)
            raise


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", type=Path)
    parser.add_argument("instance_parent", type=Path)
    args = parser.parse_args()
    try:
        result = install(args.archive, args.instance_parent)
        print("RESULT\t" + json.dumps(result, ensure_ascii=True), flush=True)
        return 0
    except Exception as error:
        print("ERROR\t" + str(error), flush=True)
        return 1


if __name__ == "__main__":
    sys.exit(main())
