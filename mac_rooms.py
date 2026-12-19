"""ZLAN1 room controller for the macOS web view."""
import ipaddress
import os
import re
import socket
import threading
from pathlib import Path

import psutil

import lan
import launcher
from mac_instances import import_zip, warnings


def interfaces():
    result = []
    for items in psutil.net_if_addrs().values():
        for a in items:
            if a.family == socket.AF_INET and a.netmask:
                n = ipaddress.IPv4Interface(a.address + "/" + a.netmask)
                if not n.ip.is_loopback and n.network.prefixlen in range(8, 31):
                    result.append(n)
    if not result:
        raise ValueError("未找到局域网 / No LAN interface")
    return result


class Rooms:
    def room_init(self):
        self.stop = threading.Event()
        self.stop.set()
        self.rooms = []
        self.host = None
        self.server = None

    def message(self, text):
        self.status = text
        self.push()
        self.notify(text)

    def stop_room(self):
        self.stop.set()
        self.host = None
        self.message("已停止分发，请退出世界结束联机 / Sharing stopped")

    def publish(self, port):
        if not self.host or not 1024 <= port <= 65535:
            raise ValueError("请先创建房间并输入游戏端口 / Create a room first")
        if self.server and self.server.is_alive():
            return
        nets = interfaces()
        room = dict(self.host, port=port)
        stop = self.stop = threading.Event()

        def ready():
            self.message("共享中 / Sharing · " + room["digest"][:10].upper() + " · " +
                         " / ".join(str(n.ip) for n in nets))

        def serve():
            try:
                lan.serve(room, nets, stop, ready)
            except Exception as e:
                self.message(str(e))
            finally:
                stop.set()

        self.server = threading.Thread(target=serve, daemon=True)
        self.server.start()

    def game_line(self, line):
        if not self.host or "[CHAT]" in line or len(line) > 2500:
            return
        match = re.search(r"(?:Started serving on (?:\S*:)?|Local game hosted on port |Started LAN server on port )(\d{4,5})\s*$", line)
        try:
            if match:
                self.publish(int(match[1]))
            elif "Stopping server" in line or "Stopping singleplayer server" in line:
                self.stop_room()
        except Exception as exc:
            self.message(str(exc))

    def join(self, room, parent):
        nets = interfaces()
        if not any(all(r[k] == room[k] for k in ("ticket","digest","port","version","modhash"))
                   for r in lan.scan(nets, room["ip"])):
            raise ValueError("房间已变化，请重新搜索 / Refresh rooms")
        for p in self.saved:
            if (p.get("digest") == room["digest"] and Path(p["gameDir"]).is_dir()
                    and launcher.version_file(Path(p["root"]), p["version"]).is_file()
                    and lan.mods(Path(p["gameDir"])) == room["modhash"]):
                return p
        archive = lan.fetch(room, nets, self.home / "incoming")
        result = import_zip(archive, parent, room)
        archive.unlink(missing_ok=True)
        return result

    def play(self, cmd, args):
        c = self.cfg.copy()
        room = args.get("room")
        if room:
            self.register(self.join(room, args["parent"]))
            c = self.cfg.copy()
        if c["version"] not in self.versions:
            raise ValueError("请选择版本 / Select a version")
        root, version = Path(c["root"]), c["version"]
        isolated = root / "versions" / version
        game = Path(c["game"]) if c.get("game") else (
            isolated if (isolated / "mods").is_dir() or (isolated / "saves").is_dir() else root)
        if cmd == "exportLan":
            info = lan.prepare(root, game, version)
            import subprocess
            subprocess.run(["open", "-R", info["path"]], check=False)
            return info["path"]
        if not launcher.NAME_PATTERN.fullmatch(c["name"]):
            raise ValueError("请设置玩家名称 / Set a player name")
        problems = warnings(game)
        if problems and not self.window.create_confirmation_dialog(
                "macOS · 兼容性 / Compatibility", "以下模组可能不兼容。继续？\nPossible issues. Continue?\n" + "\n".join(problems[:12])):
            return "已取消 / Cancelled"
        helper = False
        if cmd == "host":
            interfaces()
            if args.get("helper"):
                helper = bool(lan.offline_helper(root, game, version))
            self.host = dict(lan.prepare(root, game, version), player=c["name"], ticket=os.urandom(16).hex())
            self.message("请在游戏内对局域网开放 / Open to LAN · " + self.host["digest"][:10].upper())
        size = (c["width"], c["height"]) if c["customRes"] else (None, None)
        try:
            code = launcher.launch(root, version, c["name"], self.state()["memAlloc"], *size,
                                   game_directory=game, lan_helper=helper,
                                   lan=f"{room['ip']}:{room['port']}" if room else None,
                                   on_line=self.game_line if cmd == "host" else None)
            return f"Minecraft exit: {code}"
        finally:
            if self.host:
                self.stop_room()
