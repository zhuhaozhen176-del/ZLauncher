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
import ms_account
import time
import lan
import mac_lan_ui
import world_saves
import install_loader
from mac_instances import LOADERS, create, import_zip
from mac_rooms import Rooms, interfaces
from mac_download import install_official
from mac_progress import Progress, Cancelled

HOME = Path.home() / "Library/Application Support/ZLauncher"
UI = Path(__file__).with_name("ui.html")


def page():
    html = UI.read_text(encoding="utf-8")
    style = """<style>
    .tb-ctrl,.inst-del,#instMemBtn,#instResBtn,
    [data-page=manage],.lib-head,
    #offType,#cancelOpBtn {display:none!important}
    body{font-family:-apple-system,BlinkMacSystemFont,"PingFang SC",sans-serif}
    </style>"""
    bridge = """<script>
    let queue = Promise.resolve();
    window.chrome={webview:{postMessage(message){
      queue=queue.then(()=>window.pywebview.api.send(message))
        .catch(e=>JSON.parse(message).cmd==="officialDownload"?window.__zdownloadError(e):window.__ztoast(String(e)));
    }}};
    </script>"""
    start = html.index('<section class="page" id="page-lan">')
    end = html.index('</section>',start)
    html = html[:start] + mac_lan_ui.PAGE + html[end+len("</section>"):]
    html = html.replace("把完整游戏 ZIP 放进 game-library 文件夹，或切到官方版本联网下载", "请从官方版本下载，或在启动页导入整合包")
    html = html.replace('游戏ZIP</th>', 'Minecraft</th>').replace('ZIP大小</th>', '类型</th>')
    html = html.replace('  send("ready");',mac_lan_ui.SCRIPT+'  send("ready");')
    html = html.replace('    S=s;', '    S=s;renderRooms(s);')
    return (html.replace("</head>", style + bridge + "</head>")
            .replace('send("ready");', 'window.addEventListener("pywebviewready",()=>send("ready"));')
            .replace("Windows x64", "macOS " + platform.machine() + " · Preview"))


AGREEMENT_VERSION = "1.0"


def agreement_text(en):
    path = UI.with_name("Agreement.en.txt" if en else "Agreement.zh-CN.txt")
    text = path.read_text(encoding="utf-8-sig")
    if not text.strip():
        raise ValueError("Empty user agreement")
    return text


def show_agreement(en, initial):
    from AppKit import NSAlert, NSScrollView, NSTextView, NSFont, NSViewWidthSizable
    alert = NSAlert.alloc().init()
    title = "User agreement and privacy notice" if en else "用户协议与隐私说明"
    alert.setMessageText_(title + " · v" + AGREEMENT_VERSION)
    alert.setInformativeText_(
        "Preview status · Windows testing reached Minecraft but received HTTP 403. Mac sign-in is unverified. Without ownership verification, single-player and LAN play are unavailable. Keep your current installation."
        if en else "测试公告 · Windows 实测已从微软登录页返回，Minecraft 接口返回 HTTP 403。Mac 登录尚未实机验证。无法确认游戏权益时，单人和局域网游戏均无法启动。请保留原安装。")
    try:
        body = agreement_text(en)
    except (OSError, ValueError):
        alert.setInformativeText_("Cannot read the agreement. Reinstall ZLauncher." if en else "无法读取用户协议，请重新安装启动器。")
        alert.runModal()
        return False
    scroll = NSScrollView.alloc().initWithFrame_(((0,0),(490,290)))
    scroll.setHasVerticalScroller_(True)
    view = NSTextView.alloc().initWithFrame_(((0,0),scroll.contentSize()))
    view.setEditable_(False)
    view.setSelectable_(True)
    view.setFont_(NSFont.systemFontOfSize_(14))
    view.setHorizontallyResizable_(False)
    view.setVerticallyResizable_(True)
    view.setAutoresizingMask_(NSViewWidthSizable)
    view.textContainer().setWidthTracksTextView_(True)
    view.setString_(body)
    scroll.setDocumentView_(view)
    alert.setAccessoryView_(scroll)
    if initial:
        alert.addButtonWithTitle_("Decline and exit" if en else "拒绝并退出")
        alert.addButtonWithTitle_("Agree and continue" if en else "同意并继续")
    else:
        alert.addButtonWithTitle_("Close" if en else "关闭")
    return alert.runModal() == 1001


def accept_agreement(home, en):
    marker = home / ("agreement-v" + AGREEMENT_VERSION + ".accepted")
    if marker.is_file() and marker.read_bytes() == AGREEMENT_VERSION.encode():
        return True
    from AppKit import NSApplication
    NSApplication.sharedApplication().activateIgnoringOtherApps_(True)
    if not show_agreement(en, True):
        return False
    marker.write_text(AGREEMENT_VERSION, encoding="utf8")
    return True


class Session(Rooms):
    def __init__(self, home):
        self.home = home
        self.home.mkdir(parents=True, exist_ok=True)
        self.file = home / "preferences.json"
        self.cfg = dict(root=str(home / "minecraft"), version="", name="", lang="zh",
                        memCustom=False, memMb=3072, customRes=False, width=1280, height=720)
        if self.file.exists():
            self.cfg.update(json.loads(self.file.read_text(encoding="utf-8")))
        self.account = {}
        self.signing_in = self.checked_account = False
        self.room_init()
        self.background = None
        self.world_busy = False
        self.searching = False
        self.saved = self.cfg.pop("instances", [])
        self.cfg.setdefault("game","")
        self.cfg.setdefault("instLoc", str(home / "instances"))
        self.mode = True
        self.pkg = self.inst_name = ""
        self.catalog = []
        self.reset_loader()
        self.selected = self.query = self.status = ""
        self.busy = False
        self.action = ""
        self.progress = None
        self.update_cancel = None
        self.applying_update = False
        self.lock = threading.RLock()
        self.scan()

    def reset_loader(self, index=0):
        self.loader = index
        self.loader_versions = []
        self.apis = []
        self.loader_version = self.api = ""
        self.checked = False

    def register(self, p):
        if p not in self.saved:
            self.saved.append(p)
        self.cfg.update(root=p["root"], game=p["gameDir"], version=p["version"])
        self.scan()
        self.save()

    def scan(self):
        library = self.home / "minecraft"
        self.local = [v["id"] for v in launcher.list_versions(library)
                      if not (library / "versions" / v["id"] / ".z-downloading").exists()]
        if self.pkg not in self.local:
            self.pkg = next(iter(self.local),"")
            self.reset_loader()
        root = Path(self.cfg["root"])
        self.versions = self.local if root == library else [v["id"] for v in launcher.list_versions(root)]
        if self.cfg["version"] not in self.versions:
            self.cfg["version"] = next(iter(self.versions), "")

    def save(self):
        tmp = self.file.with_suffix(".tmp")
        tmp.write_text(json.dumps(dict(self.cfg,instances=self.saved), ensure_ascii=False), encoding="utf-8")
        tmp.replace(self.file)

    def state(self):
        c = self.cfg
        memory = psutil.virtual_memory()
        total, avail = memory.total >> 20, memory.available >> 20
        limit = max(1024, min(65536, total - 1536))
        mb = max(1024, min(limit, c["memMb"]))
        alloc = mb if c["memCustom"] else min(limit, 6144, max(1024, avail // 2))
        rows = [r for r in self.catalog if self.query.lower() in r["id"].lower()]
        self.profiles = self.saved + [dict(name=v, version=v, source="macOS",
                    root=str(self.home/"minecraft"),gameDir="") for v in self.local]
        if c["version"] and not any(p["root"]==c["root"] and p["version"]==c["version"] for p in self.profiles):
            self.profiles.append(dict(name=c["version"],version=c["version"],root=c["root"],gameDir=c["game"],source="macOS"))
        idx = next((i for i,p in enumerate(self.profiles) if p["root"]==c["root"] and p["version"]==c["version"]),-1)
        return dict(**dict(c, name=self.account.get("game", {}).get("name", "")),
                    signedIn=bool(self.account), signingIn=self.signing_in, versions=self.versions, profiles=self.profiles, selIdx=idx,
                    rooms=[dict(player=r["player"],mc=r["mc"],count=r["count"],ip=r["ip"],
                                port=r["port"],code=r["digest"][:10].upper()) for r in self.rooms],
                    lan=dict(running=self.running[3] if self.running else "", address=self.shared,
                             status=self.room_status, port=self.detected, preparing=self.preparing,
                             waiting=bool(self.host),search=self.search_status,searching=self.searching),
                    memTotal=total, memAvail=avail, memMax=limit, memAlloc=alloc,
                    packages=[dict(file="Minecraft "+v, versions=v, valid=True,status="可创建 / Ready",size="macOS") for v in self.local],
                    pkgSel=self.local.index(self.pkg) if self.pkg else -1, pkgVersions=self.local, pkgVersion=self.pkg,
                    instName=self.inst_name or self.pkg, loaderIdx=self.loader, loaderVersions=self.loader_versions,
                    loaderVersion=self.loader_version, loaderEnabled=bool(self.loader_versions),
                    fabricChecked=self.checked, fabricEnabled=bool(self.apis),fabricVersions=self.apis, fabricVersion=self.api,
                    createEnabled=bool(self.pkg and (not self.loader or self.loader_version)),
                    pkgStatus=self.status or "选择原版和加载器 / Select game and loader",
                    content=[], maint={}, busy=self.busy, importStatus=self.status,
                    java="Minecraft Java Runtime · macOS",
                    official=dict(mode=self.mode, rows=rows, typeIdx=0, selId=self.selected,
                                  loading=self.action=="officialLoad", dlEnabled=any(r["id"] == self.selected for r in rows),
                                  status=self.status or "Minecraft 1.18+ · Release"))

    def push(self):
        self.window.evaluate_js("window.__zstate(" + json.dumps(self.state()) + ")")

    def notify(self, text):
        self.window.evaluate_js("window.__ztoast(" + json.dumps(text) + ")")

    def download(self,version,progress):
        root = self.home / "minecraft"
        folder = root / "versions" / version
        folder.mkdir(parents=True, exist_ok=True)
        marker = folder / ".z-downloading"
        if version not in self.local:
            marker.touch()
            # Older builds wrote interrupted metadata straight to the final path.
            metadata = folder / (version + ".json")
            if metadata.is_file():
                try:
                    json.loads(metadata.read_text("utf-8"))
                except (ValueError, UnicodeError):
                    metadata.replace(metadata.with_suffix(".json.incomplete"))
        install_official(version, root, progress)
        progress.commit()
        if not (folder / (version + ".jar")).is_file() or not (folder / (version + ".json")).is_file():
            raise RuntimeError("缺少游戏文件 / Missing game files")
        marker.unlink(missing_ok=True)
        return root

    def event(self, key, value):
        self.window.evaluate_js("window."+key+"("+json.dumps(value)+")")

    def background_game(self,version,progress):
        state,detail="success",""
        try:
            self.download(version,progress)
            with self.lock:
                self.scan()
                self.push()
        except Cancelled:
            state="cancelled"
        except Exception as exc:
            state,detail="error",str(exc)
        finally:
            self.background=None
            self.event("downloadEvent",dict(id=version,state=state,detail=detail))

    def world_action(self,m):
        op=m["op"]
        if self.world_busy or not self.cfg.get("version") or (self.busy and (op!="list" or not self.running)):
            self.event("worldResult",dict(error="请选择实例并关闭游戏 / Select an instance and close the game"))
            return
        root=Path(self.cfg["root"])
        isolated=root/"versions"/self.cfg["version"]
        game=Path(self.cfg["game"]) if self.cfg.get("game") else (
            isolated if (isolated/"mods").is_dir() or (isolated/"saves").is_dir() else root)
        if op!="list" and m["game"]!=str(game.resolve()):
            self.event("worldResult",dict(error="实例已变化，请刷新 / Refresh the instance"))
            return
        if op=="restore" and not self.window.create_confirmation_dialog("ZLauncher",
                ("Restore this backup? The current world will be backed up first." if self.cfg["lang"]=="en"
                 else "恢复此备份？将先备份当前世界。")+"\n"+m["name"]+"\n"+m["selected"]):
            op="list"
        self.world_busy=True
        def work():
            try:
                result=world_saves.Library(game,self.home).execute(op,m["name"],m["selected"])
            except Exception as exc:
                result=dict(error=str(exc))
            self.world_busy=False
            self.event("worldResult",result)
        threading.Thread(target=work,daemon=True).start()

    def work(self, action, args=None):
        args = args or {}
        progress = self.progress
        outcome = "success"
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
                version = args.get("id",self.selected)
                if not any(r["id"] == version for r in self.catalog):
                    raise ValueError("请选择版本 / Select a release")
                root = self.download(version,progress)
                with self.lock:
                    self.cfg.update(root=str(root), version=version, game="")
                    self.mode = False
                    self.pkg = version
                    self.reset_loader()
                    self.scan()
                    self.save()
                result = f"{version} 已安装，可选加载器 / Installed. Choose a loader or launch."
            elif action == "setLoader":
                data = install_loader.list_versions(self.pkg, LOADERS[self.loader])
                self.loader_versions = data["loader_versions"]
                self.apis = data["fabric_api_versions"]
                self.api = next(iter(self.apis), "")
                self.checked = bool(self.api)
                self.loader_version = next(iter(self.loader_versions), "")
                result = self.loader_version or "无适配版本 / No compatible version"
            elif action in ("createInstance","importPack"):
                if action == "createInstance":
                    p = create(args["parent"], self.home/"minecraft", self.pkg, self.inst_name,
                               LOADERS[self.loader],self.loader_version,self.api if self.checked else "", progress=progress)
                else:
                    p = import_zip(args["file"], args["parent"])
                self.register(p)
                result = "已创建 / Installed · " + p["name"]
            else:
                if action in ("host","join","launch"):
                    if not self.account:
                        raise ValueError("请先登录 / Sign in first")
                    if self.account["game"]["expires"] <= time.time()+300:
                        renewed = ms_account.execute("renew", self.account)
                        if "error" in renewed:
                            raise ValueError(renewed["error"])
                        self.account = renewed
                result = self.play(action,args)
        except Cancelled:
            outcome = "cancelled"
            result = progress.tr("操作已取消。", "Operation cancelled.")
        except Exception as exc:
            outcome = "error"
            result = (str(exc) or type(exc).__name__)[:300]
        with self.lock:
            self.status = result
            self.busy = False
            self.action = ""
            self.progress = None
            try:
                self.push()
            finally:
                if progress:
                    progress.finish(outcome, result)
                    if action=="officialDownload":
                        self.event("downloadEvent",dict(foreground=True,id=version,state=outcome,detail=result))
                else:
                    self.notify(result)

    def account_action(self, action):
        try:
            result = ms_account.execute(action, self.account)
            if "error" in result:
                if action == "logout":
                    self.account = {}
                    result["error"] += " · 本机登录可能未清除 / Saved login may remain"
                self.notify(result["error"])
                return
            self.account = result
            if action == "login" and self.window.create_confirmation_dialog("ZLauncher",
                    "Remember this account in Keychain? Choose No on shared devices." if self.cfg["lang"]=="en"
                    else "在钥匙串中记住账号并自动登录？共享电脑请选择否。"):
                saved = ms_account.execute("remember", result)
                if "error" in saved:
                    self.notify(saved["error"])
                else:
                    self.account = saved
        finally:
            with self.lock:
                self.signing_in = False
                self.push()

    def update_command(self, m):
        import updater, webbrowser, os
        op = m["op"]
        if op == "history":
            webbrowser.open(updater.RELEASES)
            return
        if op == "cancel":
            if self.update_cancel:
                self.update_cancel.set()
            return
        def emit(event):
            if event["state"] == "exit":
                self.applying_update = False
                self.window.destroy()
                return
            self.window.evaluate_js("window.__update("+json.dumps(event)+")")
        if self.update_cancel:
            emit(dict(state="busy"))
            return
        if op=="install" and (self.running or self.busy or self.background or self.world_busy or self.signing_in):
            emit(dict(state="defer"))
            return
        self.applying_update = op=="install"
        cancel = self.update_cancel = threading.Event()
        def work():
            events = []
            def forward(e):
                if e["state"]=="progress" or (op=="start" and e["state"]=="prefs"):
                    emit(e)
                else:
                    events.append(e)
            try:
                updater.run(self.home/".updates", m, forward, os.getpid(), sys.executable, cancel)
            except Exception:
                events.append(dict(state="idle" if op=="start" or cancel.is_set() else "error"))
            self.update_cancel = None
            self.applying_update = False
            emit(events[-1] if events else dict(state="idle"))
        threading.Thread(target=work,daemon=True).start()

    def dispatch(self, m):
        cmd = m["cmd"]
        c = self.cfg
        with self.lock:
            if self.applying_update:
                return
            if cmd=="launcherUpdate":
                return self.update_command(m)
            if cmd == "agreement":
                from PyObjCTools.AppHelper import callAfter
                callAfter(show_agreement, c["lang"]=="en", False)
                return
            if cmd=="account" or (cmd=="ready" and not self.checked_account):
                if self.signing_in or self.busy:
                    self.notify("请等待当前操作结束 / Wait for the current operation to finish")
                    return
                self.checked_account = self.signing_in = True
                action = "restore" if cmd=="ready" else "logout" if self.account else "login"
                self.push()
                threading.Thread(target=self.account_action, args=(action,), daemon=True).start()
                return
            if cmd in ("launch","host","join","publish") and (self.signing_in or not self.account):
                self.notify("请先登录微软账号 / Sign in with Microsoft first")
                return
            if cmd=="world":
                self.world_action(m)
                return
            if self.world_busy and cmd in ("host","join","launch","importPack","createInstance"):
                self.notify("请等待存档操作完成 / Save operation in progress")
                return
            if cmd=="bgCancel":
                if self.background:
                    self.background.cancel()
                return
            if cmd=="bgDownload":
                version=m["id"]
                if self.background or self.busy or version in self.local or not any(r["id"]==version for r in self.catalog):
                    self.event("downloadEvent",dict(id=version,state="error",detail="请检查本机资源或稍后重试 / Check library or retry later"))
                    return
                class Target:
                    def evaluate_js(_,script):
                        data=json.loads(script[len("window.__ztask("):-1])
                        self.event("downloadEvent",dict(id=version,state="running",detail=data["detail"],percent=data["percent"]))
                self.background=Progress(Target(),c["lang"],"officialDownload",version)
                threading.Thread(target=self.background_game,args=(version,self.background),daemon=True).start()
                return
            if self.background and cmd=="officialDownload":
                raise ValueError("请加入后台队列 / Use the background queue")
            if cmd == "cancelOp":
                if self.progress:
                    self.progress.cancel()
                return
            if cmd == "stopRoom":
                self.stop_room()
                return
            if cmd == "scanLan":
                if self.searching:
                    return
                self.searching = True
                self.rooms = []
                en = c["lang"] == "en"
                self.search_status = "Searching…" if en else "正在搜索附近房间…"
                self.push()
                def search():
                    try:
                        found = lan.scan(interfaces(), m.get("target",""))
                        self.rooms = found
                        if found:
                            self.search_status = ("Exit the game before joining." if en else "加入其他房间前请先关闭当前游戏。") if self.running else ("Verify the code before joining." if en else "请核对校验码后加入。")
                        else:
                            self.search_status = ("No rooms. Check Local Network access and the host firewall, or enter the host IPv4."
                                if en else "未发现房间。请确认房主已发布，检查本地网络权限与房主防火墙，也可输入房主 IPv4 再搜索。")
                    except Exception as exc:
                        self.search_status = str(exc)
                    finally:
                        with self.lock:
                            self.searching = False
                            self.push()
                threading.Thread(target=search,daemon=True).start()
                return
            if cmd == "publish":
                port = str(m.get("port",""))
                if not port.isascii() or not port.isdigit() or not 1024 <= int(port) <= 65535:
                    raise ValueError("请输入游戏端口 1024 – 65535 / Enter the game port")
                if not self.host and not self.window.create_confirmation_dialog("共享 / Share",
                        "同子网设备可下载游戏、模组和配置。确认共享？\nShare this game, mods and settings on your subnet?"):
                    return
                self.attach_running(int(port))
                return
            if cmd == "officialDownload":
                version = m.get("id")
                if (not m.get("confirmed") or not version or version != self.selected or self.busy
                        or not any(r["id"] == version for r in self.catalog)):
                    raise ValueError("请选择可下载的版本，或等待当前任务完成 / Select an available version")
            if self.busy:
                self.push()
                self.notify(self.status)
                return
            if cmd == "setLoader":
                if not self.pkg:
                    self.notify("请选择本地版本 / Select a local version")
                    return
                self.reset_loader(m["i"])
                if not self.loader:
                    self.push()
                    return
            if cmd in ("importPack","join","createInstance","browseDefaultLocation","browseInstanceLocation"):
                import webview
                if cmd == "importPack":
                    paths = self.window.create_file_dialog(webview.FileDialog.OPEN, file_types=("Minecraft (*.zip;*.mrpack)",))
                    if not paths:
                        return
                    m["file"] = Path(paths[0])
                if cmd == "join":
                    room = self.rooms[m["i"]]
                    if m.get("code") != room["digest"][:10].upper():
                        raise ValueError("房间已变化 / Refresh rooms")
                    if not self.window.create_confirmation_dialog("信任并加入 / Trust and join",
                        room["player"]+" · "+room["version"]+" · "+room["digest"][:10].upper()+
                        "\n核对校验码。将运行房主提供的代码。\nVerify this code. This runs the host’s code."):
                        return
                    m["room"] = room
                initial = Path(c["instLoc"]).expanduser()
                paths = self.window.create_file_dialog(webview.FileDialog.FOLDER,
                            directory=str(initial if initial.is_dir() else self.home))
                if not paths:
                    return
                c["instLoc"] = paths[0]
                m["parent"] = Path(paths[0])
            if cmd == "host" and not self.window.create_confirmation_dialog("共享 / Share",
                    "同子网用户可下载模组和配置，请确认没有私人信息。\nShare mods and configs with this subnet?"):
                return
            if cmd in ("officialLoad","officialDownload","launch","createInstance","importPack",
                       "setLoader","host","join","exportLan"):
                if cmd in ("officialDownload", "createInstance"):
                    name = self.selected if cmd == "officialDownload" else self.inst_name or self.pkg
                    self.progress = Progress(self.window, c["lang"], cmd, name)
                self.action = cmd
                self.busy = True
                self.status = "正在处理 / Working · " + cmd
                self.push()
                threading.Thread(target=self.work, args=(cmd,m), daemon=True).start()
                return
            if cmd in ("newGame","libMode"):
                self.mode = m.get("official",True)
            elif cmd in ("setPackageVersion","selectPackage"):
                self.pkg = self.local[m["i"]] if cmd=="selectPackage" else m["v"]
                self.inst_name = ""
                self.reset_loader()
            elif cmd == "setInstanceName":
                self.inst_name = m["t"].strip()
            elif cmd == "setInstanceLocation":
                c["instLoc"] = m["t"]
            elif cmd == "setLoaderVersion":
                self.loader_version = m["v"]
            elif cmd == "setFabricApi":
                self.checked = m["on"]
            elif cmd == "setFabricApiVersion":
                self.api = m["v"]
            elif cmd == "browseRoot":
                import webview
                paths = self.window.create_file_dialog(webview.FileDialog.FOLDER)
                if paths:
                    c.update(root=paths[0],game="")
                    self.scan()
            elif cmd == "scanVersions":
                self.scan()
            elif cmd == "setVersion" and m["v"] in self.versions:
                c["version"] = m["v"]
            elif cmd == "selectProfile":
                p = self.profiles[m["i"]]
                c.update(root=p["root"], version=p["version"], game=p["gameDir"])
                self.scan()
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
                self.status = ("Selected " if c["lang"]=="en" else "已选 ") + self.selected
            elif cmd.startswith("win:"):
                return
            self.save()
            self.push()


class Bridge:
    def __init__(self, session):
        self._session = session

    def send(self, raw):
        message = json.loads(raw)
        try:
            self._session.dispatch(message)
        except Exception as exc:
            if message.get("cmd") == "officialDownload":
                self._session.window.evaluate_js("window.__zdownloadError(" + json.dumps(str(exc)) + ")")
            else:
                self._session.notify(str(exc))


if __name__ == "__main__":
    import webview
    if "--smoke" in sys.argv:
        from minecraft_launcher_lib._helper import get_user_agent
        from PyObjCTools.AppHelper import callAfter
        assert all("MPL-2.0" in agreement_text(en) for en in [True,False])
        assert get_user_agent() and webview.FileDialog.FOLDER
        with tempfile.TemporaryDirectory() as d:
            session = Session(Path(d))
            import nacl.signing, updater
            nacl.signing.VerifyKey(bytes.fromhex(updater.PUBLIC_KEY))
            assert "pywebviewready" in page() and session.state()["versions"] == []
            assert mc.runtime.get_executable_path("java-runtime-gamma", d) is None
        sys.exit(0)
    session = Session(HOME)
    if not accept_agreement(HOME, session.cfg["lang"]=="en"):
        sys.exit(0)
    log = (HOME / "launcher.log").open("w", encoding="utf-8", buffering=1)
    sys.stdout = sys.stderr = log
    session.window = webview.create_window("ZLauncher · macOS Preview", html=page(),
                                          js_api=Bridge(session), width=1220, height=760,
                                          min_size=(960, 600))
    def can_close():
        if session.applying_update or session.background or session.world_busy:
            session.notify("请等待存档操作完成或取消后台下载 / Finish saving or cancel background downloads")
            return False
        return True
    session.window.events.closing += can_close
    webview.start(gui="cocoa")
