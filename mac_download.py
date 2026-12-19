"""Recover interrupted official Minecraft transfers on macOS (minecraft-launcher-lib 8)."""
import lzma
from pathlib import Path
import re
import shutil
import threading

import requests
from minecraft_launcher_lib import install, runtime
from minecraft_launcher_lib._helper import get_sha1_hash, get_user_agent


class Incomplete(Exception):
    pass


def transfer(http, url, part, resume, progress, name):
    offset = part.stat().st_size if resume and part.exists() else 0
    headers = {"User-Agent": get_user_agent(), "Accept-Encoding": "identity"}
    if offset:
        headers["Range"] = f"bytes={offset}-"
    with http.get(url, headers=headers, stream=True, timeout=(12, 35)) as response:
        if response.status_code == 416 and offset:
            part.unlink(missing_ok=True)
            raise Incomplete()
        response.raise_for_status()
        total = int(response.headers.get("Content-Length", 0))
        if response.status_code == 206:
            match = re.fullmatch(r"bytes (\d+)-(\d+)/(\d+)", response.headers.get("Content-Range",""))
            if not match or int(match[1]) != offset or int(match[2]) + 1 != int(match[3]):
                part.unlink(missing_ok=True)
                raise Incomplete()
            total = int(match[3])
        elif response.status_code == 200:
            offset = 0  # Server ignored Range. Never append a full response.
        else:
            raise Incomplete()
        if response.headers.get("Content-Encoding", "identity").lower() != "identity":
            if offset:
                part.unlink(missing_ok=True)
                raise Incomplete()
            total = 0
        with part.open("ab" if offset else "wb") as output:
            for chunk in response.iter_content(65536):
                progress.check()
                output.write(chunk)
                offset += len(chunk)
                if total >= 1048576:
                    progress.show(f"{name} · {offset/1048576:.1f} / {total/1048576:.1f} MB",
                                  progress.percent, throttle=True)
        if total and offset != total:
            raise Incomplete()


def fetch(root, progress, url, path, callback, sha1=None, lzma_compressed=False,
          session=None, minecraft_directory=None, overwrite=False):
    target = Path(path)
    if not target.resolve().is_relative_to(root.resolve()):
        raise ValueError("游戏文件路径超出目录 / Invalid game path")
    progress.check()
    if target.is_file() and not overwrite and (not sha1 or get_sha1_hash(str(target)) == sha1):
        return False
    target.parent.mkdir(parents=True, exist_ok=True)
    callback["setStatus"]("Download " + target.name)
    part = target.with_name(target.name + (".lzma.part" if lzma_compressed else ".part"))
    unpacked = target.with_name(target.name + ".unpacked")
    if part.is_symlink() or unpacked.is_symlink():
        raise ValueError("无效临时文件 / Invalid temporary file")
    for attempt in range(4):
        progress.check()
        try:
            transfer(session or requests, url, part, bool(sha1), progress, target.name)
            ready = part
            if lzma_compressed:
                try:
                    with lzma.open(part) as src, unpacked.open("wb") as dst:
                        shutil.copyfileobj(src, dst)
                except (EOFError, lzma.LZMAError):
                    part.unlink(missing_ok=True)
                    raise Incomplete()
                ready = unpacked
            if sha1 and get_sha1_hash(str(ready)) != sha1:
                part.unlink(missing_ok=True)
                raise Incomplete()
            progress.check()
            ready.replace(target)
            if lzma_compressed:
                part.unlink(missing_ok=True)
            return True
        except (requests.RequestException, Incomplete) as exc:
            progress.check()
            code = exc.response.status_code if getattr(exc, "response", None) is not None else None
            if attempt == 3 or (code and code < 500 and code not in (408, 429)):
                msg = progress.tr("下载未完成，请检查网络后重新下载该版本。已校验的文件会保留。",
                                  "Download incomplete. Check your connection and retry. Verified files are kept.")
                raise RuntimeError(f"{target.name} {('HTTP '+str(code)) if code else type(exc).__name__} · {msg}") from exc
            retry = progress.tr("下载中断，正在重试", "Download interrupted. Retrying")
            progress.show(f"{target.name} · {retry} {attempt+1}/3", progress.percent)
            progress.stop.wait(2**attempt)
        finally:
            if lzma_compressed:
                unpacked.unlink(missing_ok=True)


def install_official(version, root, progress):
    # The library imports download_file into two namespaces. Route only this
    # task's callback through the resumable transport, leaving other jobs alone.
    callbacks = progress.callbacks()
    slots = threading.BoundedSemaphore(4)
    locks = [threading.Lock() for _ in range(128)]
    original = install.download_file
    runtime_original = runtime.download_file

    def download(url, path, callback=None, *args, **kwargs):
        if callback is callbacks:
            with locks[hash(str(path)) % len(locks)], slots:
                return fetch(root, progress, url, path, callback, *args, **kwargs)
        return original(url, path, callback or {}, *args, **kwargs)

    install.download_file = runtime.download_file = download
    try:
        install.install_minecraft_version(version, root, callback=callbacks)
    finally:
        install.download_file = original
        runtime.download_file = runtime_original
