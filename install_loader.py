"""Query official loader versions and install a selected loader in a staging instance.

The UI invokes this only after extracting a complete local game ZIP. It does not
download Minecraft itself unless the upstream installer needs to repair a missing
vanilla library. No Microsoft login or authentication is involved.
"""

from __future__ import annotations

import argparse
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import re
import sys
import tempfile
import urllib.parse
import urllib.request
import zipfile
import xml.etree.ElementTree as ET

import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))

FABRIC_LOADER_URL = "https://meta.fabricmc.net/v2/versions/loader/{}"
FABRIC_API_METADATA = "https://maven.fabricmc.net/net/fabricmc/fabric-api/fabric-api/maven-metadata.xml"
FABRIC_API_MAVEN = "https://maven.fabricmc.net/net/fabricmc/fabric-api/fabric-api/{0}/fabric-api-{0}.jar"
FORGE_METADATA = "https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml"
NEOFORGE_METADATA = "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml"
NEOFORGE_LEGACY_METADATA = "https://maven.neoforged.net/releases/net/neoforged/forge/maven-metadata.xml"
VERSION_PATTERN = re.compile(r"[A-Za-z0-9._+-]{1,80}\Z")
MAX_METADATA_BYTES = 2 * 1024 * 1024
MAX_API_JAR_BYTES = 30 * 1024 * 1024


def checked_version(value: str) -> str:
    if not VERSION_PATTERN.fullmatch(value):
        raise ValueError("版本号格式不安全：" + repr(value))
    return value


def fetch(url: str) -> bytes:
    response = requests.get(url, timeout=(10, 35), headers={"User-Agent": "ZLauncher/1.4.0"})
    response.raise_for_status()
    if len(response.content) > MAX_METADATA_BYTES:
        raise ValueError("官方版本清单超出安全大小上限")
    return response.content


def maven_versions(data: bytes) -> list[str]:
    root = ET.fromstring(data)
    return [node.text for node in root.findall("./versioning/versions/version") if node.text]


def version_key(value: str) -> tuple[int, ...]:
    return tuple(int(part) for part in re.findall(r"\d+", value))


def neoforge_prefix(minecraft: str) -> str:
    parts = minecraft.split(".")
    if len(parts) in (2, 3) and parts[0] == "1" and all(p.isdigit() for p in parts):
        return f"{parts[1]}.{parts[2] if len(parts) == 3 else '0'}."
    if len(parts) in (2, 3) and all(p.isdigit() for p in parts) and int(parts[0]) >= 26:
        return f"{parts[0]}.{parts[1]}.{parts[2] if len(parts) == 3 else '0'}."
    return ""


@contextmanager
def java_proxy_from_system():
    """The NeoForge Java installer does not inherit Windows' proxy settings."""
    previous = os.environ.get("JAVA_TOOL_OPTIONS")
    options = []
    proxies = urllib.request.getproxies()
    for scheme in ("http", "https"):
        proxy = proxies.get(scheme)
        if not proxy:
            continue
        parsed = urllib.parse.urlsplit(proxy)
        if not parsed.hostname or not re.fullmatch(r"[A-Za-z0-9.:-]+", parsed.hostname):
            continue
        if not parsed.port:
            continue
        options.extend((f"-D{scheme}.proxyHost={parsed.hostname}",
                        f"-D{scheme}.proxyPort={parsed.port}"))
    if options:
        os.environ["JAVA_TOOL_OPTIONS"] = " ".join(filter(None, (previous, *options)))
    try:
        yield
    finally:
        if previous is None:
            os.environ.pop("JAVA_TOOL_OPTIONS", None)
        else:
            os.environ["JAVA_TOOL_OPTIONS"] = previous


def list_versions(minecraft: str, loader: str) -> dict:
    minecraft = checked_version(minecraft)
    if loader not in ("fabric", "forge", "neoforge"):
        raise ValueError("暂不支持此加载器：" + loader)
    if loader == "fabric":
        url = FABRIC_LOADER_URL.format(urllib.parse.quote(minecraft, safe=""))
        entries = json.loads(fetch(url))
        loader_versions = list(dict.fromkeys(
            checked_version(item["loader"]["version"]) for item in entries
            if isinstance(item, dict) and isinstance(item.get("loader"), dict)
        ))
        try:
            all_api = maven_versions(fetch(FABRIC_API_METADATA))
            api_versions = sorted((checked_version(v) for v in all_api if v.endswith("+" + minecraft)),
                                  key=version_key, reverse=True)
        except requests.exceptions.RequestException:
            # Loader installation remains usable if only the separate API catalog is unavailable.
            api_versions = []
    elif loader == "forge":
        all_forge = maven_versions(fetch(FORGE_METADATA))
        loader_versions = sorted((checked_version(v[len(minecraft) + 1:]) for v in all_forge
                                  if v.startswith(minecraft + "-")), key=version_key, reverse=True)
        api_versions = []
    elif minecraft == "1.20.1":
        legacy = maven_versions(fetch(NEOFORGE_LEGACY_METADATA))
        loader_versions = sorted((checked_version(v[len(minecraft) + 1:]) for v in legacy
                                  if v.startswith(minecraft + "-")), key=version_key, reverse=True)
        api_versions = []
    else:
        prefix = neoforge_prefix(minecraft)
        all_neoforge = maven_versions(fetch(NEOFORGE_METADATA)) if prefix else []
        loader_versions = sorted((checked_version(v) for v in all_neoforge if v.startswith(prefix)),
                                  key=version_key, reverse=True) if prefix else []
        api_versions = []
    return {"loader_versions": loader_versions, "fabric_api_versions": api_versions}


def download_fabric_api(version: str, game: Path) -> None:
    version = checked_version(version)
    url = FABRIC_API_MAVEN.format(urllib.parse.quote(version, safe="+.-"))
    expected = fetch(url + ".sha256").decode("ascii").strip().split()[0].lower()
    if not re.fullmatch(r"[0-9a-f]{64}", expected):
        raise ValueError("Fabric 官方 SHA-256 清单格式无效")
    mods = game / "mods"
    mods.mkdir(parents=True, exist_ok=True)
    target = mods / ("fabric-api-" + version + ".jar")
    if target.exists():
        actual = hashlib.sha256(target.read_bytes()).hexdigest()
        if actual != expected:
            raise ValueError("实例中已有同名但内容不同的 Fabric API：" + target.name)
        print("已有相同版本 Fabric API，无需重复下载", flush=True)
        return
    temporary = target.with_name(target.name + ".part")
    print("正在下载 Fabric API " + version, flush=True)
    try:
        with requests.get(url, stream=True, timeout=(10, 40), headers={"User-Agent": "ZLauncher/1.4.0"}) as response:
            response.raise_for_status()
            count = 0
            sha = hashlib.sha256()
            with temporary.open("xb") as output:
                for chunk in response.iter_content(1024 * 1024):
                    if not chunk:
                        continue
                    count += len(chunk)
                    if count > MAX_API_JAR_BYTES:
                        raise ValueError("Fabric API 文件超出安全大小上限")
                    sha.update(chunk)
                    output.write(chunk)
        if sha.hexdigest() != expected:
            raise ValueError("Fabric API 下载文件 SHA-256 校验失败")
        with zipfile.ZipFile(temporary) as archive:
            if archive.testzip() is not None or "fabric.mod.json" not in archive.namelist():
                raise ValueError("Fabric API JAR 内容不完整")
        temporary.replace(target)
    finally:
        temporary.unlink(missing_ok=True)


def install(root: Path, game: Path, minecraft: str, loader: str,
            loader_version: str, api_version: str) -> dict:
    minecraft = checked_version(minecraft)
    loader_version = checked_version(loader_version)
    if loader not in ("fabric", "forge", "neoforge"):
        raise ValueError("暂不支持此加载器：" + loader)
    if not (root / "versions" / minecraft / (minecraft + ".json")).is_file():
        raise ValueError("实例缺少所选的原版游戏：" + minecraft)
    original = json.loads((root / "versions" / minecraft / (minecraft + ".json")).read_text(encoding="utf-8-sig"))
    if original.get("inheritsFrom"):
        raise ValueError("所选版本已经带有加载器；请选择资源 ZIP 中的原版游戏版本")

    available = list_versions(minecraft, loader)
    if loader_version not in available["loader_versions"]:
        raise ValueError("所选加载器版本未出现在官方版本清单中")
    if api_version:
        if loader != "fabric" or api_version not in available["fabric_api_versions"]:
            raise ValueError("所选 Fabric API 版本与游戏版本不匹配")

    import minecraft_launcher_lib
    import install_mrpack
    import launcher

    if loader == "neoforge":
        from minecraft_launcher_lib.mod_loader import ModLoader
        if minecraft == "1.20.1":
            from minecraft_launcher_lib.mod_loader._forge import Forge

            class LegacyNeoForge(Forge):
                def get_minecraft_versions(self, stable_only):
                    return [minecraft]

                def get_loader_versions(self, minecraft_version, stable_only):
                    return available["loader_versions"]

                def get_installer_url(self, minecraft_version, selected_version):
                    full = minecraft_version + "-" + selected_version
                    return ("https://maven.neoforged.net/releases/net/neoforged/forge/"
                            + full + "/forge-" + full + "-installer.jar")

            mod_loader = ModLoader(LegacyNeoForge())
        else:
            from minecraft_launcher_lib.mod_loader._neoforge import Neoforge

            class OfficialNeoForge(Neoforge):
                def get_minecraft_versions(self, stable_only):
                    return [minecraft]

                def get_loader_versions(self, minecraft_version, stable_only):
                    return available["loader_versions"]

            mod_loader = ModLoader(OfficialNeoForge())
    else:
        mod_loader = minecraft_launcher_lib.mod_loader.get_mod_loader(loader)

    major = launcher.selected_java_major(root, minecraft)
    java = launcher.ensure_java(launcher.BASE, major)
    callback = {"setStatus": lambda message: print(message, flush=True)}
    installer_temp = root.parent / "loader-installer-temp"
    with install_mrpack.use_instance_tempdir(installer_temp), \
            install_mrpack.use_bundled_java_for_install(minecraft_launcher_lib), \
            java_proxy_from_system():
        print("正在安装 " + loader + " " + loader_version, flush=True)
        installed_version = install_mrpack.retry_network_install(
            lambda: mod_loader.install(minecraft, str(root), loader_version=loader_version,
                                       callback=callback, java=str(java)), loader + " 安装")
    import shutil
    shutil.rmtree(installer_temp, ignore_errors=True)
    if not (root / "versions" / installed_version / (installed_version + ".json")).is_file():
        raise ValueError("加载器未生成可启动的游戏版本：" + installed_version)
    if api_version:
        download_fabric_api(api_version, game)
    return {"version": installed_version}


def main() -> int:
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="command", required=True)
    listing = sub.add_parser("list")
    listing.add_argument("minecraft")
    listing.add_argument("loader", choices=("fabric", "forge", "neoforge"))
    installing = sub.add_parser("install")
    installing.add_argument("root")
    installing.add_argument("game")
    installing.add_argument("minecraft")
    installing.add_argument("loader", choices=("fabric", "forge", "neoforge"))
    installing.add_argument("loader_version")
    installing.add_argument("fabric_api_version")
    args = parser.parse_args()
    try:
        result = list_versions(args.minecraft, args.loader) if args.command == "list" else install(
            Path(args.root), Path(args.game), args.minecraft, args.loader,
            args.loader_version, args.fabric_api_version)
        print("RESULT\t" + json.dumps(result, ensure_ascii=False), flush=True)
        return 0
    except Exception as error:
        print("ERROR\t" + str(error), flush=True)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
