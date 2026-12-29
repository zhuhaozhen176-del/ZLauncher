"""Signed, user-approved ZLauncher release updates. Only fixed GitHub assets are executable."""
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import sys
import tempfile
import time

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))

REPO = "zhuhaozhen176-del/ZLauncher"
RELEASES = f"https://github.com/{REPO}/releases"
PUBLIC_KEY = "06dffdf2d1c615083dc9d00c7051e8ee3df108f8280dbdea4ecf972ead6f48e0"
VERSION = "1.8.0"
BUILD = 1080001
DEFAULTS = dict(auto=True, preview=False, preload=False, skip="")
TAG = re.compile(r"v(\d{1,4})\.(\d{1,4})\.(\d{1,4})(?:-[A-Za-z0-9.-]{1,40})?")
EXT = {"win-x64": "exe", "mac-arm64": "dmg", "mac-x64": "dmg"}


def target():
    if sys.platform == "win32":
        return "win-x64"
    if sys.platform == "darwin":
        return "mac-arm64" if platform.machine() == "arm64" else "mac-x64"
    raise ValueError("platform")


def version(tag):
    return tuple(map(int, TAG.fullmatch(tag).groups()))


def check_manifest(envelope, tag, system, preview):
    from nacl.signing import VerifyKey
    signed = bytes.fromhex(envelope["signed"])
    raw = VerifyKey(bytes.fromhex(PUBLIC_KEY)).verify(signed)
    data = json.loads(raw)
    if (data["tag"] != tag or data["platform"] != system or data["repo"] != REPO
            or not TAG.fullmatch(tag) or type(data["preview"]) is not bool
            or (data["preview"] and not preview) or ("-" in tag and not data["preview"])
            or type(data["build"]) is not int or type(data["size"]) is not int
            or not 0 < data["size"] <= 512*1024**2
            or not re.fullmatch("[a-f0-9]{64}", data["sha256"])):
        raise ValueError("invalid release")
    return data


def newer(item):
    return item["build"] > BUILD and version(item["tag"]) >= version("v"+VERSION)


def get_json(url, limit):
    import requests
    with requests.get(url, timeout=(5, 12), stream=True, headers={"User-Agent":"ZLauncher/"+VERSION}) as r:
        r.raise_for_status()
        if not r.url.startswith("https://"):
            raise ValueError("redirect")
        raw = bytearray()
        for chunk in r.iter_content(16384):
            raw.extend(chunk)
            if len(raw) > limit:
                raise ValueError("size")
        return json.loads(raw)


def candidates(rows, system, preview):
    name = "update-" + system + ".json"
    for row in rows:
        tag = row["tag_name"]
        if (row.get("draft") or (row["prerelease"] and not preview) or not TAG.fullmatch(tag)
                or version(tag) < version("v"+VERSION)):
            continue
        assets = {a["name"] for a in row["assets"]}
        if name in assets and ("ZLauncher-"+system+"."+EXT[system]) in assets:
            yield tag, row["prerelease"]


def discover(system, preview):
    import requests
    try:
        rows = get_json(f"https://api.github.com/repos/{REPO}/releases?per_page=30", 4*1024**2)
    except requests.HTTPError as exc:
        if exc.response.status_code not in (403,429):
            raise
        rows = get_json(f"https://raw.githubusercontent.com/{REPO}/main/update-index.json", 128*1024)
    found = []
    for tag, channel in list(candidates(rows, system, preview))[:6]:
        envelope = get_json(f"{RELEASES}/download/{tag}/update-{system}.json", 65536)
        info = check_manifest(envelope, tag, system, preview)
        if info["preview"] == channel and newer(info):
            found.append((info, envelope))
    return max(found, key=lambda pair: pair[0]["build"], default=(None, None))


def save(path, data):
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(data), encoding="utf-8")
    tmp.replace(path)


def read_prefs(folder):
    try:
        values = json.loads((folder/"settings.json").read_text("utf-8"))
        return {k:values[k] for k, v in DEFAULTS.items() if type(values[k]) is type(v)} | {
            k:v for k,v in DEFAULTS.items() if type(values[k]) is not type(v)}
    except (ValueError, OSError, KeyError, TypeError):
        return DEFAULTS.copy()


def run(folder, message, emit, parent, executable, cancel=None):
    op = message["op"]
    prefs = read_prefs(folder)
    if op in ("pref","reset","skip"):
        folder.mkdir(parents=True, exist_ok=True)
        if op == "pref":
            for key in ("auto","preview","preload"):
                if type(message.get(key)) is bool:
                    prefs[key] = message[key]
        else:
            prefs["skip"] = "" if op == "reset" else message["tag"]
        save(folder/"settings.json", prefs)
        return emit(dict(state="prefs", **prefs))
    auto = op == "start"
    if auto:
        emit(dict(state="prefs", **prefs))
        if not prefs["auto"]:
            return
    system = target()
    if op in ("start","check"):
        info, envelope = discover(system, prefs["preview"])
        if not info or (auto and prefs["skip"] == info["tag"]):
            return emit(dict(state="latest", silent=auto))
        folder.mkdir(parents=True, exist_ok=True)
        save(folder/(info["tag"]+".json"), envelope)
        if not auto or not prefs["preload"]:
            return emit(dict(state="offer", info=info))
    elif op in ("download","install"):
        tag = message["tag"]
        if not TAG.fullmatch(tag):
            raise ValueError("tag")
        envelope = json.loads((folder/(tag+".json")).read_text("utf-8"))
        info = check_manifest(envelope, tag, system, prefs["preview"])
        if not newer(info):
            raise ValueError("downgrade")
    else:
        raise ValueError("operation")
    file = folder/(info["sha256"]+"."+EXT[system])
    if op != "install":
        import reliable_download
        last = 0
        def progress(done, total):
            nonlocal last
            if (cancel and cancel.is_set()) or (not cancel and (folder/"cancel").exists()):
                raise RuntimeError("cancelled")
            if time.monotonic()-last > .2:
                last = time.monotonic()
                emit(dict(state="progress", percent=min(100,done*100//total), silent=auto))
        reliable_download.disk_precheck(folder, info["size"]*2, "ZLauncher")
        url = f"{RELEASES}/download/{info['tag']}/ZLauncher-{system}.{EXT[system]}"
        reliable_download.fetch(url, file, {"sha256":info["sha256"]}, expected_size=info["size"],
                                max_size=info["size"], progress=progress, timeout=(8,25))
        if (cancel and cancel.is_set()) or (not cancel and (folder/"cancel").exists()):
            return emit(dict(state="idle"))
        return emit(dict(state="ready", info=info))
    with file.open("rb") as stream:
        if file.stat().st_size != info["size"] or hashlib.file_digest(stream,"sha256").hexdigest()!=info["sha256"]:
            raise ValueError("digest")
    if system == "win-x64":
        subprocess.Popen([str(file),"--update",str(parent),str(executable)],close_fds=True)
    else:
        stage_mac(file, parent, executable)
    emit(dict(state="exit"))


def stage_mac(dmg, parent, executable):
    app = Path(executable).resolve().parents[2]
    if app.name != "ZLauncher.app" or not os.access(app.parent,os.W_OK):
        raise PermissionError("Move ZLauncher to Applications")
    with tempfile.TemporaryDirectory() as mount:
        subprocess.run(["/usr/bin/hdiutil","attach","-readonly","-nobrowse","-mountpoint",mount,str(dmg)],
                       check=True, timeout=90)
        try:
            stage = Path(tempfile.mkdtemp(prefix=".zupdate-",dir=app.parent))
            new = stage/"new.app"
            subprocess.run(["/usr/bin/ditto",mount+"/ZLauncher.app",str(new)],check=True)
            subprocess.run(["/usr/bin/codesign","--verify","--deep",str(new)],check=True)
        finally:
            subprocess.run(["/usr/bin/hdiutil","detach",mount],check=True)
    script = """
    for i in {1..60}; do kill -0 "$1" 2>/dev/null || break; sleep 1; done
    kill -0 "$1" 2>/dev/null && exit 1
    /bin/mv "$2" "$3/previous.app" || exit 1
    if /bin/mv "$3/new.app" "$2" && /usr/bin/open "$2"; then exit 0; fi
    if [ -d "$2" ]; then /bin/mv "$2" "$3/failed.app" || exit 1; fi
    /bin/mv "$3/previous.app" "$2" && /usr/bin/open "$2"
    """
    subprocess.Popen(["/bin/bash","-c",script,"updater",str(parent),str(app),str(stage)],
                     cwd="/", start_new_session=True, stdin=subprocess.DEVNULL,
                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


if __name__ == "__main__":
    def report(event):
        print("UPDATE "+json.dumps(event),flush=True)
    try:
        run(Path(__file__).resolve().parent/".updates", json.loads(sys.stdin.readline()),
            report, os.getppid(), sys.argv[1])
    except Exception:
        report(dict(state="idle" if (Path(__file__).resolve().parent/".updates/cancel").exists() else "error"))
