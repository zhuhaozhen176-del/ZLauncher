"""ZLauncher macOS preview. Keep mutable data outside the .app bundle."""
import json
from pathlib import Path
import platform
import sys
import threading
import tempfile

import minecraft_launcher_lib as mc
import psutil
import launcher

HOME = Path.home() / "Library/Application Support/ZLauncher"
UI = Path(__file__).with_name("ui.html")


def page():
    html = UI.read_text(encoding="utf-8")
    style = """<style>
    .tb-ctrl,.inst-del,#importPackBtn,#instMemBtn,#instResBtn,
    [data-page=manage],[data-page=lan],.lib-head,#libSeg,#libLocal,
    #offType,#browseDefLocBtn,#cancelOpBtn {display:none!important}
    body{font-family:-apple-system,BlinkMacSystemFont,"PingFang SC",sans-serif}
    </style>"""
    bridge = """<script>
    let queue = Promise.resolve();
    window.chrome={webview:{postMessage(message){
      queue=queue.then(()=>window.pywebview.api.send(message))
        .catch(e=>window.__ztoast(String(e)));
    }}};
    </script>"""
    return (html.replace("</head>", style + bridge + "</head>")
            .replace('send("ready");', 'window.addEventListener("pywebviewready",()=>send("ready"));')
            .replace("Windows x64", "macOS " + platform.machine() + " · Preview"))


class Session:
    def __init__(self, home):
        self.home = home
        self.home.mkdir(parents=True, exist_ok=True)
        self.file = home / "preferences.json"
        self.cfg = dict(root=str(home / "minecraft"), version="", name="", lang="zh",
                        memCustom=False, memMb=3072, customRes=False, width=1280, height=720)
        if self.file.exists():
            self.cfg.update(json.loads(self.file.read_text(encoding="utf-8")))
        self.catalog = []
        self.selected = self.query = self.status = ""
        self.busy = False
        self.lock = threading.RLock()
        self.scan()

    def scan(self):
        self.versions = [v["id"] for v in launcher.list_versions(Path(self.cfg["root"]))]
        if self.cfg["version"] not in self.versions:
            self.cfg["version"] = next(iter(self.versions), "")

    def save(self):
        tmp = self.file.with_suffix(".tmp")
        tmp.write_text(json.dumps(self.cfg, ensure_ascii=False), encoding="utf-8")
        tmp.replace(self.file)

    def state(self):
        c = self.cfg
        memory = psutil.virtual_memory()
        total, avail = memory.total >> 20, memory.available >> 20
        limit = max(1024, min(65536, total - 1536))
        mb = max(1024, min(limit, c["memMb"]))
        alloc = mb if c["memCustom"] else min(limit, 6144, max(1024, avail // 2))
        rows = [r for r in self.catalog if self.query.lower() in r["id"].lower()]
        profiles = [dict(name=v, version=v, source="macOS") for v in self.versions]
        return dict(**c, versions=self.versions, profiles=profiles,
                    selIdx=self.versions.index(c["version"]) if c["version"] else -1,
                    memTotal=total, memAvail=avail, memMax=limit, memAlloc=alloc,
                    packages=[], pkgSel=-1, pkgVersions=[], instLoc=str(self.home / "minecraft"),
                    loaderIdx=0, content=[], maint={}, busy=self.busy, importStatus=self.status,
                    java="Minecraft Java Runtime · macOS",
                    official=dict(mode=True, rows=rows, typeIdx=0, selId=self.selected,
                                  loading=self.busy, dlEnabled=any(r["id"] == self.selected for r in rows),
                                  status=self.status or "Minecraft 1.18+ · Release"))

    def push(self):
        self.window.evaluate_js("window.__zstate(" + json.dumps(self.state()) + ")")

    def notify(self, text):
        self.window.evaluate_js("window.__ztoast(" + json.dumps(text) + ")")

    def work(self, action):
        try:
            c = self.cfg.copy()
            if action == "officialLoad":
                entries = mc.utils.get_version_list()
                rows = [dict(id=v["id"], type="Release", time=str(v["releaseTime"])[:10], local="")
                        for v in entries if v["type"] == "release"
                        and v["id"].replace(".", "").isdigit()
                        and tuple(map(int, v["id"].split(".")[:2])) >= (1, 18)]
                with self.lock:
                    self.catalog = rows
                    self.selected = ""
                result = f"{len(rows)} versions"
            elif action == "officialDownload":
                version = self.selected
                if not any(r["id"] == version for r in self.catalog):
                    raise ValueError("请选择版本 / Select a release")
                root = self.home / "minecraft"
                mc.install.install_minecraft_version(version, root)
                with self.lock:
                    self.cfg.update(root=str(root), version=version)
                    self.scan()
                    self.save()
                result = f"{version} 已安装，请返回启动页 / Installed. Open Launch."
            else:
                if c["version"] not in self.versions:
                    raise ValueError("请先选择版本 / Select a version")
                size = (c["width"], c["height"]) if c["customRes"] else (None, None)
                code = launcher.launch(Path(c["root"]), c["version"], c["name"],
                                       self.state()["memAlloc"], *size)
                result = f"Minecraft exit: {code}"
        except Exception as exc:
            result = (str(exc) or type(exc).__name__)[:300]
        with self.lock:
            self.status = result
            self.busy = False
            self.push()
            self.notify(result)

    def dispatch(self, m):
        cmd = m["cmd"]
        c = self.cfg
        with self.lock:
            if self.busy:
                self.notify(self.status)
                return
            if cmd in ("officialLoad", "officialDownload", "launch"):
                self.busy = True
                self.status = {"officialLoad":"获取版本列表 / Loading…",
                               "officialDownload":"安装游戏和 Java / Installing…",
                               "launch":"启动或运行中 / Starting or running…"}[cmd]
                self.push()
                threading.Thread(target=self.work, args=(cmd,), daemon=True).start()
                return
            if cmd == "browseRoot":
                import webview
                paths = self.window.create_file_dialog(webview.FileDialog.FOLDER)
                if paths:
                    c["root"] = paths[0]
                    self.scan()
            elif cmd == "scanVersions":
                self.scan()
            elif cmd == "setVersion" and m["v"] in self.versions:
                c["version"] = m["v"]
            elif cmd == "selectProfile":
                c["version"] = self.versions[m["i"]]
            elif cmd == "setName":
                c["name"] = m["name"].strip()
            elif cmd == "setMemMode":
                c["memCustom"] = m["custom"]
            elif cmd == "setMemMb":
                c["memMb"] = max(1024, min(self.state()["memMax"], int(m["mb"])))
            elif cmd == "setRes":
                c.update(customRes=m["custom"], width=m["w"], height=m["h"])
            elif cmd == "setLang":
                c["lang"] = "en" if m["en"] else "zh"
            elif cmd == "officialSearch":
                self.query = m["q"]
            elif cmd == "selectOfficial":
                self.selected = m["id"]
            elif cmd.startswith("win:"):
                return
            self.save()
            self.push()


class Bridge:
    def __init__(self, session):
        self._session = session

    def send(self, raw):
        self._session.dispatch(json.loads(raw))


if __name__ == "__main__":
    import webview
    if "--smoke" in sys.argv:
        with tempfile.TemporaryDirectory() as d:
            session = Session(Path(d))
            assert "pywebviewready" in page() and session.state()["versions"] == []
            assert mc.runtime.get_executable_path("java-runtime-gamma", d) is None
        sys.exit(0)
    session = Session(HOME)
    log = (HOME / "launcher.log").open("w", encoding="utf-8", buffering=1)
    sys.stdout = sys.stderr = log
    session.window = webview.create_window("ZLauncher · macOS Preview", html=page(),
                                          js_api=Bridge(session), width=1220, height=760,
                                          min_size=(960, 600))
    webview.start(gui="cocoa")
