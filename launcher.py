"""Portable Minecraft launcher for Windows x64.

Launch argument construction and native extraction use minecraft-launcher-lib
(BSD-2-Clause). Java is downloaded only when the selected version needs it.
"""

from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

import minecraft_launcher_lib


BASE = Path(__file__).resolve().parent
sys.path.insert(0, str(BASE))
import ms_account
from java_runtime import ensure_java


class LaunchError(Exception):
    pass


def version_file(root: Path, version: str) -> Path:
    if not version or version != Path(version).name or any(c in version for c in "\\/:"):
        raise LaunchError("无效的版本名称。")
    return root / "versions" / version / f"{version}.json"


def read_version(root: Path, version: str, seen: set[str] | None = None) -> dict:
    seen = seen or set()
    if version in seen:
        raise LaunchError("版本继承关系出现循环。")
    seen.add(version)
    path = version_file(root, version)
    if not path.is_file():
        raise LaunchError(f"缺少版本描述文件：{path}")
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        raise LaunchError(f"无法读取版本描述文件：{path}: {exc}") from exc
    parent = data.get("inheritsFrom")
    if parent:
        inherited = read_version(root, parent, seen)
        inherited.update({k: v for k, v in data.items() if k not in ("libraries", "arguments")})
        return inherited
    return data


def java_major(root: Path, version: str) -> int:
    data = read_version(root, version)
    specified = data.get("javaVersion", {}).get("majorVersion")
    if isinstance(specified, int) and specified > 0:
        return specified
    names = [str(data.get("id", "")), version]
    for name in names:
        match = re.search(r"(?:^|[^\d])1\.(\d+)(?:\.(\d+))?(?:$|[^\d])", name)
        if match:
            minor = int(match.group(1))
            patch = int(match.group(2) or 0)
            if minor < 17:
                return 8
            if minor < 18:
                return 16
            if minor < 20 or (minor == 20 and patch < 5):
                return 17
            return 21
        if re.search(r"(?:^|[^\d])26\.\d+", name):
            return 25
    raise LaunchError("版本描述文件没有 Java 版本信息，且无法从游戏版本推断。")


def selected_java_major(root: Path, version: str) -> int:
    required = java_major(root, version)
    if required <= 8:
        return 8
    if required <= 17:
        return 17
    if required <= 21:
        return 21
    return required


def list_versions(root: Path) -> list[dict]:
    versions = root / "versions"
    if not versions.is_dir():
        return []
    result = []
    for folder in sorted(versions.iterdir(), key=lambda p: p.name.lower()):
        if not folder.is_dir() or not (folder / f"{folder.name}.json").is_file():
            continue
        try:
            required = java_major(root, folder.name)
            result.append({"id": folder.name, "java": required})
        except LaunchError:
            result.append({"id": folder.name, "java": None})
    return result


def protected_command(command, main, identity):
    bootstrap = BASE / "ZAccountBootstrap.jar"
    if not bootstrap.is_file() or main not in command or command.count("Z_AUTH_PIPE") != 1:
        raise LaunchError("游戏登录参数异常 / Invalid game login arguments")
    index = command.index(main)
    cp = command.index("-cp")+1
    if cp >= index or command.index("Z_AUTH_PIPE") <= index:
        raise LaunchError("不支持的启动参数 / Unsupported arguments")
    command[cp] = str(bootstrap) + os.pathsep + command[cp]
    command.insert(index, "ZAccountBootstrap")
    return [s.replace("${clientid}", ms_account.CLIENT).replace("${auth_xuid}", identity["xuid"]) for s in command]


def safe_line(line, token):
    if token in line or re.search(r"(?i)access[_-]?token|refresh[_-]?token|bearer |XBL3\.0|eyJ[\w-]+\.", line):
        return "[ZLauncher] sensitive log omitted\n"
    return line


def verify_local_files(root: Path, version: str, command: list[str]) -> None:
    missing: list[Path] = []
    if "-cp" not in command:
        raise LaunchError("版本启动参数没有 Java classpath，无法安全验证离线文件。")
    classpath = command[command.index("-cp") + 1]
    for entry in classpath.split(os.pathsep):
        if entry and not Path(entry).is_file():
            missing.append(Path(entry))

    data = read_version(root, version)
    asset_name = data.get("assets") or data.get("assetIndex", {}).get("id")
    if asset_name:
        index = root / "assets" / "indexes" / f"{asset_name}.json"
        if not index.is_file():
            missing.append(index)
        else:
            try:
                objects = json.loads(index.read_text(encoding="utf-8")).get("objects", {})
            except (OSError, json.JSONDecodeError) as exc:
                raise LaunchError(f"资源索引无法读取：{index}: {exc}") from exc
            for obj in objects.values():
                file_hash = obj.get("hash", "")
                if len(file_hash) != 40:
                    continue
                object_path = root / "assets" / "objects" / file_hash[:2] / file_hash
                if not object_path.is_file():
                    missing.append(object_path)
                    if len(missing) >= 12:
                        break

    if missing:
        examples = "\n".join(f"  {item}" for item in missing[:10])
        raise LaunchError(
            f"本地安装不完整，至少缺少 {len(missing)} 个游戏文件（仅显示前 10 个）：\n{examples}\n"
            "请在游戏资源库下载或导入完整的游戏本体，再重新创建实例。"
        )


def resolve_java(root, version):
    if sys.platform == "darwin":
        from minecraft_launcher_lib import runtime
        from lan import chain
        component = next((j["component"] for _, data in chain(root, version)
                          if (j := data.get("javaVersion", {})).get("component")), "")
        if not re.fullmatch(r"[a-z0-9][a-z0-9-]+", component):
            raise LaunchError("缺少有效的 macOS Java 组件名称")
        java = runtime.get_executable_path(component, root)
        if not java:
            runtime.install_jvm_runtime(component, root)
            java = runtime.get_executable_path(component, root)
        if not java or not os.access(java, os.X_OK):
            raise LaunchError("无法运行 macOS Java")
    else:
        java = ensure_java(BASE, selected_java_major(root, version))
    return java


def ensure_platform_files(root, version):
    """Only fetch hash-pinned, missing official libraries for this platform."""
    from minecraft_launcher_lib._helper import parse_rule_list
    from minecraft_launcher_lib.natives import get_natives
    from reliable_download import fetch
    from lan import chain
    for _, data in chain(root, version):
        for lib in data.get("libraries", []):
            if "rules" in lib and not parse_rule_list(lib["rules"], {}):
                continue
            downloads = lib.get("downloads", {})
            native = get_natives(lib) if "natives" in lib else ""
            for item in (downloads.get("artifact"), downloads.get("classifiers", {}).get(native)):
                if not item:
                    continue
                rel, digest = item.get("path", ""), item.get("sha1", "")
                if not re.fullmatch(r"[a-zA-Z0-9_+./-]+", rel) or ".." in rel or rel.startswith("/"):
                    continue
                target = root / "libraries" / rel
                if target.exists() or not target.resolve().is_relative_to((root / "libraries").resolve()):
                    continue
                if item.get("url") == "https://libraries.minecraft.net/" + rel and re.fullmatch("[0-9a-f]{40}", digest):
                    fetch(item["url"], target, {"sha1": digest}, expected_size=item.get("size"))


def launch(root: Path, version: str, username: str, memory_mb: int,
           width: int | None = None, height: int | None = None,
           game_directory: Path | None = None, lan=None, lan_helper=False, on_line=None, on_started=None, identity=None) -> int:
    if not identity or identity["name"] != username or identity["expires"] <= time.time():
        raise LaunchError("请先登录 / Sign in first")
    if lan_helper:
        raise LaunchError("OfflineLAN unavailable")
    if not 1024 <= memory_mb <= 65536:
        raise LaunchError("内存设置须在 1024–65536 MB 之间。")
    if (width is None) != (height is None):
        raise LaunchError("自定义分辨率须同时提供宽度和高度。")
    if width is not None and (not 640 <= width <= 7680 or not 480 <= height <= 4320):
        raise LaunchError("初始分辨率超出允许范围。")
    root = root.expanduser().resolve()
    if not root.is_dir():
        raise LaunchError(f"游戏根目录不存在：{root}")
    major = selected_java_major(root, version)
    try:
        java = resolve_java(root, version)
    except Exception as error:
        raise LaunchError("准备 Java " + str(major) + " 失败：" + str(error)) from error
    isolated = root / "versions" / version
    game_dir = (game_directory.expanduser().resolve() if game_directory is not None else
                isolated if (isolated / "mods").is_dir() or (isolated / "saves").is_dir() else root)
    if not game_dir.is_dir():
        raise LaunchError(f"实例游戏目录不存在：{game_dir}")
    cache_home = Path.home() / "Library/Caches/ZLauncher" if sys.platform == "darwin" else BASE
    natives_dir = cache_home / "cache" / "natives" / version
    natives_dir.mkdir(parents=True, exist_ok=True)
    options = {
        "username": username,
        "uuid": identity["uuid"],
        "token": "Z_AUTH_PIPE",
        "executablePath": str(java),
        "jvmArguments": ["-Xms512M", f"-Xmx{memory_mb}M"],
        "launcherName": "ZLauncher",
        "launcherVersion": "1.8.0",
        "gameDirectory": str(game_dir),
        "nativesDirectory": str(natives_dir),
    }
    if width is not None:
        options.update({"customResolution": True,
                        "resolutionWidth": str(width), "resolutionHeight": str(height)})
    if sys.platform == "darwin" or lan or (root / ".zlan-package").is_file():
        ensure_platform_files(root, version)
    command = minecraft_launcher_lib.command.get_minecraft_command(version, root, options)
    if sys.platform == "darwin" and "-XstartOnFirstThread" not in command:
        command.insert(1, "-XstartOnFirstThread")
    if lan:
        from lan import base_version
        import ipaddress
        host, port = lan.rsplit(":", 1)
        ipaddress.IPv4Address(host)
        if not 1024 <= int(port) <= 65535:
            raise LaunchError("局域网端口无效")
        if tuple(map(int, base_version(root, version).split(".")[:2])) >= (1, 20):
            command.extend(["--quickPlayMultiplayer", lan])
        else:
            command.extend(["--server", host, "--port", port])
    verify_local_files(root, version, command)
    command = protected_command(command, read_version(root, version)["mainClass"], identity)
    import world_saves
    world_saves.before_launch(game_dir)
    print(f"正在从本地启动 {version}；Java {major}；游戏目录 {game_dir}", flush=True)
    minecraft_launcher_lib.natives.extract_natives(version, root, natives_dir)
    if identity["expires"] <= time.time():
        raise LaunchError("登录已过期 / Sign in again")
    # Minecraft and its mods have no use for the importer's developer key.
    game_env = {k: v for k, v in os.environ.items() if k.upper() != "ZLAUNCHER_CURSEFORGE_API_KEY"}
    with subprocess.Popen(command, cwd=game_dir, env=game_env, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, errors="replace") as proc:
        proc.stdin.write(identity["token"] + "\n")
        proc.stdin.close()
        if on_started:
            on_started(proc)
        else:
            print("ZGAME_PID " + str(proc.pid), flush=True)
        for line in proc.stdout:
            line = safe_line(line, identity["token"])
            print(line, end="", flush=True)
            if on_line:
                on_line(line)
        return proc.wait()


def main() -> int:
    parser = argparse.ArgumentParser(description="ZLauncher Microsoft Preview")
    sub = parser.add_subparsers(dest="action", required=True)
    scan = sub.add_parser("list")
    scan.add_argument("directory")
    run = sub.add_parser("launch")
    run.add_argument("directory")
    run.add_argument("version")
    run.add_argument("username")
    run.add_argument("memory_mb", type=int)
    run.add_argument("width", type=int, nargs="?")
    run.add_argument("height", type=int, nargs="?")
    run.add_argument("--lan")
    run.add_argument("--lan-helper", action="store_true")
    run.add_argument("--game-dir", dest="game_directory")
    args = parser.parse_args()
    try:
        if args.action == "list":
            print(json.dumps(list_versions(Path(args.directory)), ensure_ascii=False))
            return 0
        return launch(Path(args.directory), args.version, args.username, args.memory_mb,
                      args.width, args.height,
                      Path(args.game_directory) if args.game_directory else None, args.lan, args.lan_helper,
                      identity=json.loads(sys.stdin.readline().lstrip("\ufeff")))
    except (LaunchError, OSError, ValueError, KeyError) as exc:
        print(f"启动失败：{exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
