"""Per-game-directory world snapshots shared by Windows and macOS."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import sys
import tempfile
import uuid
import zipfile
from datetime import datetime

HOME = (Path.home() / "Library/Application Support/ZLauncher" if sys.platform == "darwin"
        else Path(__file__).resolve().parent)


def plain(p):
    if p.is_symlink() or p.is_junction():
        raise ValueError("拒绝链接文件 / Link not allowed: " + str(p))
    return p


def leaf(name):
    if (not name or name in (".","..") or name.endswith((" ", ".")) or
            any(c in name for c in "/\\:\0") or (os.name=="nt" and os.path.isreserved(name))):
        raise ValueError("无效文件名 / Invalid filename")
    return name


def stamp(path):
    return datetime.fromtimestamp(path.stat().st_mtime).strftime("%Y-%m-%d %H:%M:%S")


def tree(world):
    def fail(err):
        raise err
    files = []
    for root, dirs, names in os.walk(plain(world), onerror=fail):
        for d in dirs:
            plain(Path(root)/leaf(d))
        for name in names:
            if name == "session.lock":
                continue
            p = plain(Path(root)/leaf(name))
            info = p.stat()
            if not stat.S_ISREG(info.st_mode):
                raise ValueError(str(p))
            files.append((p.relative_to(world).as_posix(),info.st_size,info.st_mtime_ns))
    return sorted(files)


class Library:
    def __init__(self, game, home=None):
        self.game = Path(game).resolve(strict=True)
        self.saves = plain(self.game/"saves")
        key = hashlib.sha256(os.fsencode(os.path.normcase(str(self.game)))).hexdigest()[:24]
        self.store = plain(plain((home or HOME)/"save-backups")/key)
        self.flag = plain(self.store/"automatic")
        if self.store.is_relative_to(self.saves):
            raise ValueError("备份位置冲突 / Invalid backup location")

    def folder(self, name):
        key = hashlib.sha256(leaf(name).encode()).hexdigest()
        return plain(self.store/key)

    def worlds(self):
        if self.saves.is_dir():
            for p in self.saves.iterdir():
                if p.is_dir() and plain(plain(p)/"level.dat").is_file():
                    yield p

    def snapshots(self, name):
        return sorted((plain(p) for p in self.folder(name).glob("*.zip") if p.is_file()),
                      key=lambda p:p.stat().st_mtime_ns,reverse=True)

    def backup(self, name, kind):
        world = plain(self.saves/leaf(name))
        if not plain(world/"level.dat").is_file():
            raise ValueError("无有效存档 / Missing level.dat")
        folder = self.folder(name)
        folder.mkdir(parents=True,exist_ok=True)
        files = tree(world)
        signature = hashlib.sha256(json.dumps(files).encode()).hexdigest()
        auto = [p for p in self.snapshots(name) if p.name.startswith("auto-")]
        if kind=="auto" and auto:
            try:
                with zipfile.ZipFile(auto[0]) as z:
                    if z.comment == signature.encode():
                        return
            except zipfile.BadZipFile:
                pass
        if shutil.disk_usage(folder).free < sum(x[1] for x in files)+16777216:
            raise OSError("备份空间不足 / Not enough backup space")
        dest = folder/(kind+"-"+datetime.now().strftime("%Y%m%d-%H%M%S-%f")+".zip")
        plain(folder/"name.txt").write_text(name,encoding="utf8")
        with tempfile.TemporaryDirectory(dir=folder) as temp:
            tmp = Path(temp)/"world.zip"
            with zipfile.ZipFile(tmp,"x",compression=zipfile.ZIP_DEFLATED,compresslevel=1) as z:
                for rel,_,_ in files:
                    z.write(plain(world/rel),rel)
                z.comment = signature.encode()
            if files != tree(world):
                raise RuntimeError("存档正在变化，请关闭游戏 / World changed during backup")
            tmp.replace(dest)
        if kind=="auto":
            for old in auto[2:]:
                old.unlink()

    def restore(self,name,selected):
        src = self.folder(name)/leaf(selected)
        if src not in self.snapshots(name):
            raise ValueError("找不到备份 / Backup unavailable")
        world = plain(self.saves/leaf(name))
        self.saves.mkdir(exist_ok=True)
        with tempfile.TemporaryDirectory(dir=self.saves,prefix=".restore-") as stage:
            with zipfile.ZipFile(src) as z:
                if "level.dat" not in z.namelist() or sum(x.file_size for x in z.infolist())+16777216 > shutil.disk_usage(stage).free:
                    raise ValueError("备份无效或空间不足 / Invalid backup or insufficient space")
                for item in z.infolist():
                    dst = Path(stage).joinpath(*(leaf(x) for x in item.filename.split("/")))
                    dst.parent.mkdir(parents=True,exist_ok=True)
                    with z.open(item) as r, dst.open("xb") as w:
                        shutil.copyfileobj(r,w,1024*1024)
            old = self.saves/(".previous-"+uuid.uuid4().hex)
            if world.exists():
                self.backup(name,"before")
                world.rename(old)
            try:
                Path(stage).rename(world)
            except Exception:
                if old.exists():
                    old.rename(world)
                raise
            if old.exists():
                shutil.rmtree(old)

    def execute(self, op, name="", selected=""):
        if op in ("on","off"):
            self.store.mkdir(parents=True,exist_ok=True)
            if op=="on":
                self.flag.touch()
            else:
                self.flag.unlink(missing_ok=True)
        elif op=="backup":
            self.backup(name,"manual")
        elif op=="restore":
            self.restore(name,selected)
        elif op!="list":
            raise ValueError(op)
        worlds = {p.name:stamp(p/"level.dat") for p in self.worlds()}
        for p in self.store.glob("*/name.txt"):
            if plain(p.parent) and plain(p).is_file():
                n=p.read_text(encoding="utf8")
                if self.folder(n)==p.parent:
                    worlds.setdefault(n,"")
        rows=[]
        for n,time in worlds.items():
            backups=[dict(id=p.name,date=stamp(p),size=p.stat().st_size,kind=p.name.split("-")[0])
                     for p in self.snapshots(n)]
            if time or backups:
                rows.append(dict(name=n,date=time,backups=backups))
        return dict(game=str(self.game),auto=self.flag.is_file(),rows=sorted(rows,key=lambda r:r["date"],reverse=True))


def before_launch(game):
    lib = Library(game)
    if lib.flag.is_file():
        for world in lib.worlds():
            lib.backup(world.name,"auto")


if __name__=="__main__":
    try:
        data=json.load(sys.stdin)
        print(json.dumps(Library(data["game"]).execute(data["op"],data["name"],data["selected"])))
    except Exception as exc:
        print(json.dumps(dict(error=str(exc))))
