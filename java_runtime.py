"""On-demand Eclipse Temurin JRE installation for the portable launcher."""

from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time
import uuid
import zipfile

import requests

from reliable_download import fetch, disk_precheck


API = "https://api.adoptium.net/v3/assets/latest/{major}/hotspot"
HEADERS = {"User-Agent": "ZLauncher/1.4.0 (Windows x64 portable runtime)"}
MAX_DOWNLOAD = 400 * 1024 * 1024
MAX_EXTRACTED = 2 * 1024 * 1024 * 1024


def _status(message: str) -> None:
    print("JAVA_STATUS\t" + message, flush=True)


def _installed_java(folder: Path, major: int) -> Path | None:
    if not folder.is_dir():
        return None
    for candidate in folder.glob("*/bin/java.exe"):
        try:
            result = subprocess.run([str(candidate), "-version"], capture_output=True,
                                    text=True, timeout=15, check=False)
            match = re.search(r'version "(\d+)(?:\.(\d+))?', result.stderr + result.stdout)
            found = int(match.group(1)) if match else 0
            if found == 1 and match and match.group(2):
                found = int(match.group(2))
            if result.returncode == 0 and found == major:
                return candidate
        except (OSError, subprocess.TimeoutExpired):
            continue
    return None


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def _official_package(major: int) -> tuple[str, str, int]:
    response = requests.get(API.format(major=major),
                            params={"architecture": "x64", "image_type": "jre",
                                    "os": "windows", "vendor": "eclipse"},
                            headers=HEADERS, timeout=(15, 30))
    response.raise_for_status()
    releases = response.json()
    if not isinstance(releases, list) or not releases:
        raise RuntimeError(f"Temurin 没有提供 Java {major} 的 Windows x64 JRE。")
    binary = releases[0].get("binary", {})
    package = binary.get("package", {})
    url = package.get("link", "")
    checksum = package.get("checksum", "")
    size = package.get("size", 0)
    if binary.get("architecture") != "x64" or binary.get("os") != "windows" or \
            binary.get("image_type") != "jre" or not url.startswith("https://") or \
            not re.fullmatch(r"[0-9a-fA-F]{64}", checksum) or \
            not isinstance(size, int) or size <= 0 or size > MAX_DOWNLOAD:
        raise RuntimeError("Temurin 返回的运行时元数据无效。")
    return url, checksum.lower(), size


def _download(url: str, destination: Path, checksum: str, size: int) -> None:
    _status("正在下载 Eclipse Temurin Java 运行时……")
    last_report = 0.0

    def report(received, total):
        nonlocal last_report
        now = time.monotonic()
        if now - last_report >= 0.8 or received >= total:
            print(f"JAVA_PROGRESS\t{received}\t{total}", flush=True)
            last_report = now

    fetch(url, destination, {"sha256": checksum}, expected_size=size,
          max_size=MAX_DOWNLOAD, progress=report, headers=HEADERS)


def _extract(archive: Path, folder: Path) -> None:
    _status("正在安全解压 Java 到 runtimes 文件夹……")
    with zipfile.ZipFile(archive) as bundle:
        members = bundle.infolist()
        if len(members) > 30000:
            raise RuntimeError("Java 压缩包文件数量异常。")
        total = 0
        for member in members:
            name = member.filename.replace("\\", "/")
            parts = name.split("/")
            if not name or name.startswith("/") or ":" in name or \
                    any(part in (".", "..") for part in parts) or \
                    ((member.external_attr >> 16) & 0xF000) == 0xA000:
                raise RuntimeError("Java 压缩包包含不安全路径。")
            total += member.file_size
            if total > MAX_EXTRACTED:
                raise RuntimeError("Java 解压后超过安全大小限制。")
        for member in members:
            target = folder.joinpath(*member.filename.replace("\\", "/").split("/"))
            if member.is_dir():
                target.mkdir(parents=True, exist_ok=True)
            else:
                target.parent.mkdir(parents=True, exist_ok=True)
                with bundle.open(member) as source, target.open("xb") as output:
                    shutil.copyfileobj(source, output, length=1024 * 1024)


def ensure_java(base: Path, major: int) -> Path:
    """Return a verified java.exe, downloading once only when missing."""
    if major < 8 or major > 40:
        raise RuntimeError(f"不支持 Java {major} 运行时。")
    runtimes = base / "runtimes"
    runtimes.mkdir(parents=True, exist_ok=True)
    destination = runtimes / f"unpacked-{major}"
    installed = _installed_java(destination, major)
    if installed:
        return installed

    archive = runtimes / f"java{major}.zip"
    checksum_file = runtimes / f"java{major}.sha256"
    with tempfile.TemporaryDirectory(prefix=f".java-{major}-", dir=runtimes) as temporary:
        stage = Path(temporary) / "extracted"
        stage.mkdir()
        reusable = archive.is_file()
        if reusable and checksum_file.is_file():
            expected = checksum_file.read_text(encoding="ascii").strip().lower()
            reusable = bool(re.fullmatch(r"[0-9a-f]{64}", expected)) and _sha256(archive) == expected
        if reusable:
            try:
                _status(f"找到本地 Java {major} 压缩包，正在验证并部署……")
                _extract(archive, stage)
                reusable = _installed_java(stage, major) is not None
            except (OSError, RuntimeError, zipfile.BadZipFile):
                reusable = False
        if not reusable:
            if archive.exists():
                archive.rename(runtimes / f"java{major}-invalid-{uuid.uuid4().hex[:8]}.zip")
            if checksum_file.exists():
                checksum_file.rename(runtimes / f"java{major}-invalid-{uuid.uuid4().hex[:8]}.sha256")
            shutil.rmtree(stage)
            stage.mkdir()
            _status(f"本机缺少 Java {major}，正在查询 Eclipse Temurin 官方下载信息……")
            url, checksum, size = _official_package(major)
            disk_precheck(runtimes, size * 5 + 256 * 1024**2, "Java 下载与解压")
            _download(url, archive, checksum, size)
            _extract(archive, stage)
            if _installed_java(stage, major) is None:
                raise RuntimeError("下载的 Java 无法运行或主版本不匹配，未部署。")
            checksum_file.write_text(checksum + "\n", encoding="ascii")

        if destination.exists():
            destination.rename(runtimes / f"unpacked-{major}-invalid-{uuid.uuid4().hex[:8]}")
        os.replace(stage, destination)

    installed = _installed_java(destination, major)
    if installed is None:
        raise RuntimeError("Java 部署完成但未找到可用的 java.exe。")
    _status(f"Java {major} 已准备好，继续启动游戏……")
    return installed
