"""Verified HTTP downloads with retry and Range-based resume.

Only files with a trusted digest may resume from an earlier partial file.
The completed destination is never exposed until the digest is verified.
"""

from __future__ import annotations

import hashlib
from contextlib import contextmanager
from pathlib import Path
import re
import shutil
import threading
import time

import requests


class DownloadError(RuntimeError):
    pass


def describe_error(error: Exception) -> str:
    if isinstance(error, requests.Timeout):
        return "连接或读取超时；请检查网络后重试"
    if isinstance(error, requests.HTTPError):
        code = error.response.status_code if error.response is not None else "未知"
        return f"下载站点返回 HTTP {code}；可能是资源暂时不可用或需要授权"
    if isinstance(error, requests.ConnectionError):
        return "网络连接中断；请检查网络、代理或防火墙后重试"
    if isinstance(error, PermissionError):
        return "无法写入目标目录；请检查文件是否被占用及目录权限"
    if isinstance(error, OSError) and getattr(error, "errno", None) == 28:
        return "磁盘空间不足；请清理空间后重试"
    return str(error)


def disk_precheck(folder: Path, needed: int, label: str) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    free = shutil.disk_usage(folder).free
    if free < needed:
        raise DownloadError(f"{label}磁盘空间不足：至少需要 {needed / 1024**3:.1f} GB，当前剩余 {free / 1024**3:.1f} GB。")


def _digests(path: Path, hashes: dict[str, str]) -> bool:
    state = {name: hashlib.new(name) for name in hashes}
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            for digest in state.values():
                digest.update(block)
    return all(state[name].hexdigest().lower() == expected.lower()
               for name, expected in hashes.items())


def fetch(url: str, target: Path, hashes: dict[str, str], *, expected_size: int | None = None,
          max_size: int = 2 * 1024**3, attempts: int = 3, timeout: tuple[int, int] = (15, 60),
          session=None, progress=None, headers=None) -> int:
    if not url.startswith("https://"):
        raise DownloadError("下载地址不是 HTTPS：" + url)
    if not hashes or any(name not in ("sha1", "sha256", "sha512") or
                         not re.fullmatch(r"[0-9a-fA-F]{" + str(hashlib.new(name).digest_size * 2) + r"}", value)
                         for name, value in hashes.items()):
        raise DownloadError("缺少可信的文件校验值：" + target.name)
    if expected_size is not None and (expected_size < 0 or expected_size > max_size):
        raise DownloadError("文件清单大小超过安全上限：" + target.name)
    target.parent.mkdir(parents=True, exist_ok=True)
    if target.is_file() and (expected_size is None or target.stat().st_size == expected_size) and _digests(target, hashes):
        return target.stat().st_size
    part = target.with_name(target.name + ".part")
    getter = session.get if session is not None else requests.get
    last_error = None
    for attempt in range(1, attempts + 1):
        offset = part.stat().st_size if part.is_file() else 0
        if offset > max_size:
            part.unlink()
            offset = 0
        request_headers = dict(headers or {})
        if offset:
            request_headers["Range"] = f"bytes={offset}-"
        try:
            with getter(url, headers=request_headers, stream=True, timeout=timeout) as response:
                if not response.url.startswith("https://"):
                    raise DownloadError("下载重定向到非 HTTPS 地址。")
                if response.status_code == 416 and part.is_file() and _digests(part, hashes):
                    part.replace(target)
                    return target.stat().st_size
                response.raise_for_status()
                append = offset > 0 and response.status_code == 206 and \
                    response.headers.get("Content-Range", "").startswith(f"bytes {offset}-")
                if offset and not append:
                    offset = 0  # The server ignored Range; restart safely.
                count = offset
                with part.open("ab" if append else "wb") as output:
                    for chunk in response.iter_content(chunk_size=1024 * 1024):
                        if not chunk:
                            continue
                        count += len(chunk)
                        if count > max_size:
                            raise DownloadError("下载超过安全大小限制：" + target.name)
                        output.write(chunk)
                        if progress is not None:
                            progress(count, expected_size or 0)
            if expected_size is not None and count != expected_size:
                raise DownloadError(f"文件长度不符：{target.name}，清单 {expected_size} 字节，实际 {count} 字节。")
            if not _digests(part, hashes):
                part.unlink(missing_ok=True)
                raise DownloadError("文件哈希校验失败：" + target.name)
            part.replace(target)
            return count
        except (requests.RequestException, OSError, DownloadError) as error:
            last_error = error
            if attempt >= attempts or (isinstance(error, requests.HTTPError) and
                                       error.response is not None and error.response.status_code not in
                                       (408, 429, 500, 502, 503, 504)):
                break
            print(f"下载中断，准备续传 {target.name}（{attempt + 1}/{attempts}）：{error}", flush=True)
            time.sleep(min(6, attempt * 2))
    raise DownloadError(f"{target.name} 下载失败；可稍后重试，已下载部分会用于续传。原因：{describe_error(last_error)}")


@contextmanager
def minecraft_library_downloads(minecraft_launcher_lib):
    """Make hash-addressed Mojang library downloads retryable and resumable."""
    from minecraft_launcher_lib._helper import check_path_inside_minecraft_directory

    original = minecraft_launcher_lib.install.download_file
    locks = {}
    guard = threading.Lock()

    def wrapped(url, path, callback=None, sha1=None, lzma_compressed=False,
                session=None, minecraft_directory=None, overwrite=False):
        if minecraft_directory is not None:
            check_path_inside_minecraft_directory(minecraft_directory, path)
        if not sha1 or lzma_compressed:
            return original(url, path, callback=callback or {}, sha1=sha1,
                            lzma_compressed=lzma_compressed, session=session,
                            minecraft_directory=minecraft_directory, overwrite=overwrite)
        with guard:
            lock = locks.setdefault(str(path), threading.Lock())
        with lock:
            if callback:
                callback.get("setStatus", lambda _: None)("Download " + Path(path).name)
            fetch(url, Path(path), {"sha1": sha1}, session=session)
        return True

    minecraft_launcher_lib.install.download_file = wrapped
    try:
        yield
    finally:
        minecraft_launcher_lib.install.download_file = original
