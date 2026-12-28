"""Z Launcher LAN. Only the selected package is served, never a directory."""
import hashlib, ipaddress, json, os, re, shutil, socket, sys, threading, time, zipfile
from pathlib import Path
BASE = Path(__file__).resolve().parent
if sys.platform == "darwin":
    BASE = Path.home() / "Library/Caches/ZLauncher"
CACHE = BASE / "lan-packs"
PORT = 38461
GROUP = "239.255.38.46"
QUERY = b"ZLAN1?"
LIMIT = 20 * 1024**3
BLOCK = 1024**2
FOLDERS = ("mods","config","defaultconfigs","kubejs","scripts","tacz","datapacks","global_packs","moonlight-global-datapacks","resourcepacks","shaderpacks","patchouli_books")
def emit(**data):
    print(json.dumps(data,ensure_ascii=False),flush=True)
def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f,"sha256").hexdigest()
def leaf(s):
    if not isinstance(s,str) or not s or s in (".","..") or re.search(r'[\\/:*?"<>|\x00-\x1f]',s) or s.endswith((" ",".")):
        raise ValueError("无效版本名称")
    return s
def chain(root,version):
    seen=set()
    while version:
        leaf(version)
        if version in seen or len(seen)>16: raise ValueError("版本继承循环")
        seen.add(version)
        folder=root/"versions"/version
        path=folder/(version+".json")
        safe(root,path)
        data=json.loads(path.read_text(encoding="utf-8-sig"))
        yield path,data
        version=data.get("inheritsFrom")
def base_version(root,version):
    items=list(chain(root,version))
    path,d=items[-1]
    for s in (d.get("clientVersion"),d.get("id"),path.stem,version):
        m=re.search(r"(?<![\d.])(1\.\d+(?:\.\d+)?|2[6-9]\.\d+(?:\.\d+)?)(?![\d.])",str(s))
        if m:
            if tuple(map(int,m[1].split(".")[:2])) < (1,18): break
            return m[1]
    raise ValueError("局域网需要可识别的 Minecraft 1.18 或更高版本")
def safe(root,path):
    if not path.resolve().is_relative_to(root.resolve()) or path.is_symlink() or path.is_junction():
        raise ValueError("不能共享链接文件 "+str(path))
def walk(root,folder):
    if not folder.exists(): return
    safe(root,folder)
    for parent,dirs,files in os.walk(folder,onerror=fail):
        for n in sorted(dirs+files):
            p=Path(parent)/n
            if p.is_symlink() or p.is_junction(): raise ValueError("不支持链接 "+str(p))
        dirs.sort()
        for n in sorted(files): yield Path(parent)/n
def fail(e): raise e
def entries(root,game,version):
    for path,data in chain(root,version):
        yield path,".minecraft/"+path.relative_to(root).as_posix()
        jar=path.with_suffix(".jar")
        if jar.exists():
            safe(root,jar)
            yield jar,".minecraft/"+jar.relative_to(root).as_posix()
    for folder in ("libraries","assets"):
        for p in walk(root,root/folder):
            if p.suffix.lower() in (".jar",".zip",".json",".xml",".sha1",".lzma",".txt",".bin",".dat") or (folder=="assets" and re.fullmatch("[a-f0-9]{40}",p.name)):
                yield p,".minecraft/"+p.relative_to(root).as_posix()
    for folder in FOLDERS:
        for p in walk(game,game/folder):
            rel=p.relative_to(game).as_posix()
            if folder=="mods" and p.suffix.lower()!=".jar": continue
            if re.search(r"(?i)(token|password|credential|account|session|api[-_]?key|secret|webhook|/logs/|/cache/|/backups/|\.log$|\.bak$|\.tmp$|\.pem$|\.key$)",rel): continue
            if folder=="config" and p.stat().st_size < 2*BLOCK and re.search(rb'(?i)(?:access[_-]?token|password|api[_-]?key|webhook|secret)["\x27 ]*\s*[:=]\s*["\x27]?[a-z0-9_/.-]{6}',p.read_bytes()): continue
            yield p,"instance/"+rel
def signature(rows):
    return hashlib.sha256(json.dumps(sorted(rows),separators=(",",":")).encode()).hexdigest()
def mods(game):
    return signature([(p.relative_to(game).as_posix(),sha(p)) for p in walk(game,game/"mods") if p.suffix.lower()==".jar"])
def prepare(root,game,version):
    mc=base_version(root,version)
    CACHE.mkdir(exist_ok=True, parents=True)
    key=signature([str(root.resolve()),str(game.resolve()),version])
    meta=CACHE/(key+".json")
    emit(status="正在检查游戏文件和模组 SHA-256…")
    paths=list(entries(root,game,version))
    size=sum(p.stat().st_size for p,n in paths)
    if size>LIMIT or len(paths)>200000: raise ValueError("联机包超过 20 GB 或 20 万个文件")
    rows=[(n,sha(p)) for p,n in paths]
    fp=signature(rows)
    mh=signature([(n[9:],h) for n,h in rows if n.startswith("instance/mods/")])
    count=sum(n.startswith("instance/mods/") for n,h in rows)
    out=CACHE/(key+".zip")
    if meta.exists() and out.exists():
        old=json.loads(meta.read_text())
        if old["fp"]==fp and old["digest"]==sha(out):
            return dict(old,path=str(out),cached=True)
    if shutil.disk_usage(CACHE).free<size+128*BLOCK: raise ValueError("联机包缓存磁盘空间不足")
    part=out.with_suffix(".part")
    try:
        with zipfile.ZipFile(part,"w",allowZip64=True) as z:
            done=0
            for (p,n),(_,expected) in zip(paths,rows):
                h=hashlib.sha256()
                with p.open("rb") as src,z.open(n,"w",force_zip64=True) as dst:
                    while b:=src.read(BLOCK):
                        h.update(b)
                        dst.write(b)
                if h.hexdigest()!=expected: raise ValueError("打包时文件发生变化，请重新开房")
                done+=p.stat().st_size
                if done//(64*BLOCK) != (done-p.stat().st_size)//(64*BLOCK): emit(status="正在导出联机包…",percent=int(90*done/max(1,size)))
        if mods(game)!=mh: raise ValueError("模组发生变化，请重试")
        info=dict(fp=fp,digest=sha(part),length=part.stat().st_size,version=version,mc=mc,modhash=mh,count=count)
        part.replace(out)
        meta.write_text(json.dumps(info))
        return dict(info,path=str(out),cached=False)
    finally: part.unlink(missing_ok=True)


def local(ip,nets):
    a=ipaddress.IPv4Address(ip)
    return any(a in n.network for n in nets)
def valid(r):
    if not all(type(r[k]) is int for k in ("port","length","count")): return False
    if not all(re.fullmatch("[0-9a-f]{64}",r[k]) for k in ("digest","modhash")): return False
    leaf(r["version"])
    if not re.fullmatch(r"(?:1\.(?:18|19|[2-9]\d)|2[6-9]\.\d+)(?:\.\d+)?",r["mc"]): return False
    return (0<r["length"]<=LIMIT+128*BLOCK and 1024<=r["port"]<=65535 and
            0<=r["count"]<=200000 and len(r["version"])<=160 and
            re.fullmatch(r"[\w\u3400-\u9fff]{1,16}",r["player"]) and re.fullmatch(r"[0-9.]{3,16}",r["mc"]) and
            re.fullmatch("[0-9a-f]{32}",r["ticket"]))
def serve(room,nets,stop=None,ready=None):
    standalone = stop is None
    path=Path(room.pop("path"))
    if path.parent.resolve()!=CACHE.resolve() or not valid(room): raise ValueError("联机包信息无效")
    room={k:room[k] for k in ("player","mc","version","digest","modhash","length","count","port","ticket")}
    packet=b"ZLAN1 "+json.dumps(room,ensure_ascii=False).encode()
    stop=stop or threading.Event()
    def watch():
        os.read(0,1)
        stop.set()
    def discovery():
        while not stop.is_set():
            try:
                msg,peer=udp.recvfrom(128)
                if msg==b"ZLAN1?" and local(peer[0],nets): udp.sendto(packet,peer)
            except OSError: pass
    from contextlib import contextmanager
    @contextmanager
    def slots_guard(conn,slots):
        try:
            with conn:
                yield
        finally:
            slots.release()
    def transfer(conn):
        with slots_guard(conn,slots):
            try:
                conn.settimeout(15)
                with conn.makefile("rb") as reader:
                    prefix=reader.read(len(QUERY))
                    if prefix==QUERY:
                        conn.sendall(packet+b"\n")
                        return
                    if prefix+reader.read(32-len(QUERY))!=room["ticket"].encode(): raise OSError("invalid ticket")
                with path.open("rb") as f:
                    while not stop.is_set() and (b:=f.read(BLOCK)): conn.sendall(b)
            except OSError: pass
    slots=threading.BoundedSemaphore(4)
    with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as udp,socket.socket() as tcp:
        udp.bind(("",PORT))
        for n in nets:
            try:
                udp.setsockopt(socket.IPPROTO_IP,socket.IP_ADD_MEMBERSHIP,
                               socket.inet_aton(GROUP)+socket.inet_aton(str(n.ip)))
            except OSError:
                pass
        if sys.platform != "win32":
            tcp.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
        tcp.bind(("",PORT))
        tcp.listen(5)
        tcp.settimeout(.5)
        if standalone: threading.Thread(target=watch,daemon=True).start()
        udp.settimeout(.5)
        threading.Thread(target=discovery,daemon=True).start()
        if ready: ready()
        emit(ready=True)
        while not stop.is_set():
            try: conn,peer=tcp.accept()
            except socket.timeout: continue
            if local(peer[0],nets) and slots.acquire(False):
                threading.Thread(target=transfer,args=(conn,),daemon=True).start()
            else: conn.close()
def scan(nets,target):
    import select
    target=(target or "").strip()
    if target:
        addr=ipaddress.IPv4Address(target)
        if addr.is_multicast or not any(addr in n.network and addr not in
                (n.network.broadcast_address,n.network.network_address) for n in nets):
            raise ValueError("请输入同一局域网内的房主 IPv4 / Enter the host LAN IPv4")
    clients={}
    rooms={}
    def accept(msg,ip):
        if not msg.startswith(b"ZLAN1 ") or not local(ip,nets) or (target and ip!=target):
            return
        try:
            r=json.loads(msg[6:])
            if valid(r) and len(rooms)<64:
                rooms[ip]={k:r[k] for k in ("player","mc","version","digest","modhash","length","count","port","ticket")}
                rooms[ip]["ip"]=ip
        except (ValueError,KeyError,TypeError,RecursionError):
            pass
    try:
        for n in nets:
            if target and addr not in n.network:
                continue
            sock=socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
            try:
                sock.setsockopt(socket.SOL_SOCKET,socket.SO_BROADCAST,1)
                sock.bind((str(n.ip),0))
                clients[sock]=[target] if target else [str(n.network.broadcast_address),"255.255.255.255"]
                if not target:
                    sock.setsockopt(socket.IPPROTO_IP,socket.IP_MULTICAST_IF,socket.inet_aton(str(n.ip)))
                    sock.setsockopt(socket.IPPROTO_IP,socket.IP_MULTICAST_TTL,1)
                    clients[sock].append(GROUP)
            except OSError:
                if sock not in clients:
                    sock.close()
        sent=False
        for delay in (.35,.55,.85):
            for sock,addresses in clients.items():
                for ip in addresses:
                    try:
                        sock.sendto(QUERY,(ip,PORT))
                        sent=True
                    except OSError:
                        pass
            end=time.monotonic()+delay
            while clients and time.monotonic()<end and not (target and rooms):
                for sock in select.select(list(clients),[],[],max(0,end-time.monotonic()))[0]:
                    try:
                        msg,(ip,port)=sock.recvfrom(2048)
                        if port==PORT:
                            accept(msg,ip)
                    except OSError:
                        pass
            if target and rooms:
                break
        if target and not rooms:
            # Same subnet only. Reuse the existing pack socket if UDP is filtered.
            try:
                with socket.create_connection((target,PORT),timeout=2) as conn:
                    conn.sendall(QUERY)
                    conn.shutdown(socket.SHUT_WR)
                    with conn.makefile("rb") as stream:
                        accept(stream.readline(2049),target)
            except OSError:
                pass
        if not sent and not rooms:
            raise ValueError("无法发送搜索请求，请检查本地网络权限 / Check local network access")
        if __name__=="__main__":
            emit(rooms=list(rooms.values()))
        return list(rooms.values())
    finally:
        for sock in clients:
            sock.close()

def fetch(r,nets,folder):
    if not valid(r) or not local(r["ip"],nets): raise ValueError("无效的房间信息")
    folder.mkdir(exist_ok=True,parents=True)
    out=folder/(r["digest"]+".zip")
    if out.exists() and sha(out)==r["digest"]: return out
    if shutil.disk_usage(folder).free<r["length"]+128*BLOCK: raise ValueError("临时下载空间不足")
    part=out.with_suffix(".part")
    try:
        with socket.create_connection((r["ip"],PORT),timeout=8) as s,part.open("wb") as f:
            s.settimeout(40)
            s.sendall(r["ticket"].encode())
            h=hashlib.sha256()
            done=last=0
            while done<r["length"]:
                b=s.recv(min(BLOCK,r["length"]-done))
                if not b: raise IOError("房间已关闭或传输中断，请重新搜索")
                f.write(b)
                h.update(b)
                done+=len(b)
                if time.monotonic()-last>.25:
                    emit(status=f"接收联机包 {done//BLOCK} / {r['length']//BLOCK} MB",percent=int(45*done/r["length"]))
                    last=time.monotonic()
        if h.hexdigest()!=r["digest"]: raise ValueError("联机包 SHA-256 不一致，已拒绝安装")
        part.replace(out)
        return out
    finally: part.unlink(missing_ok=True)
def offline_helper(root,game,version):
    sys.path.insert(0,str(BASE))
    import requests
    from reliable_download import fetch as download
    if "fabricmc" not in next(chain(root,version))[1].get("mainClass",""):
        raise ValueError("此选项仅支持 Fabric。其他加载器请取消勾选。")
    ids=set()
    for p in (game/"mods").glob("*.jar"):
        try:
            with zipfile.ZipFile(p) as z: ids.add(json.loads(z.read("fabric.mod.json"))["id"])
        except (ValueError,KeyError,zipfile.BadZipFile): pass
    if "offlinelan" in ids: return
    if "fabric-api" not in ids: raise ValueError("请先安装 Fabric API，或取消勾选 OfflineLAN")
    mc=base_version(root,version)
    folder=BASE/"cache"/"lan-helper"/mc
    jar=folder/"offlinelan.jar"
    stamp=folder/"sha512"
    if jar.is_file() and stamp.is_file() and hashlib.sha512(jar.read_bytes()).hexdigest()==stamp.read_text():
        return jar
    emit(status="正在从 Modrinth 获取 OfflineLAN…")
    resp=requests.get("https://api.modrinth.com/v2/project/pimmstPB/version",params={"loaders":'["fabric"]',"game_versions":json.dumps([mc])},headers={"User-Agent":"ZLauncher/1.7.0"},timeout=15)
    resp.raise_for_status()
    for v in resp.json():
        if mc not in v["game_versions"] or "fabric" not in v["loaders"] or v["version_type"]!="release": continue
        item=next((f for f in v["files"] if f["primary"] and f["filename"].endswith(".jar")),None)
        if not item or not item["url"].startswith("https://cdn.modrinth.com/data/pimmstPB/"): continue
        digest=item["hashes"]["sha512"]
        download(item["url"],jar,{"sha512":digest},expected_size=item["size"],max_size=10*BLOCK)
        stamp.write_text(digest)
        return jar
    raise ValueError("没有适配此版本的 OfflineLAN 正式版，请取消勾选后重试")


def main():
    req=json.loads(sys.stdin.buffer.readline())
    op=req["op"]
    nets=[ipaddress.IPv4Interface(n) for n in req.get("nets",[])]
    if op=="prepare":
        root,game,version=Path(req["root"]),Path(req["game"]),req["version"]
        helper=offline_helper(root,game,version) if req.get("helper") else None
        emit(**prepare(root,game,version),helper=bool(helper))
    elif op=="serve": serve(req["room"],nets)
    elif op=="scan": scan(nets,req["target"])
    elif op=="fetch": emit(path=str(fetch(req["room"],nets,BASE/"cache"/"lan")))
    elif op=="check":
        game=Path(req["game"])
        emit(match=game.is_dir() and mods(game)==req["modhash"])
if __name__=="__main__":
    try: main()
    except Exception as e:
        emit(error=str(e))
        sys.exit(1)



