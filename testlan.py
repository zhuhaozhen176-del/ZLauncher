import json,subprocess,pathlib,os,sys,zipfile,hashlib,shutil,tempfile
from pathlib import Path
import lan
env=dict(os.environ,PYTHONIOENCODING="utf-8")
def run(data):
    p=subprocess.run(['payload/python/python.exe','-B','lan.py'],input=json.dumps(data).encode()+b'\n',env=env,capture_output=True,timeout=90)
    assert not p.returncode,(p.stdout[-500:],p.stderr[-500:])
    return json.loads(p.stdout.splitlines()[-1])
p=Path(os.environ['ZLAUNCHER_TEST_INSTANCE'])
r=run(dict(op="prepare",root=str(p/".minecraft"),game=str(p/"game"),version="fabric-loader-0.19.3-1.20.1"))
assert r["cached"] and r["count"]==86
with zipfile.ZipFile(r["path"]) as z:
    assert not any(a.startswith(("instance/saves/","instance/logs/","instance/screenshots/","instance/usercache")) for a in z.namelist())
print('cached pack',r['length'],flush=True)
nets=['127.0.0.1/255.0.0.0']
r.update(player='房主',ticket=os.urandom(16).hex(),port=54321)
s=subprocess.Popen(['payload/python/python.exe','-B','lan.py'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,env=env)
try:
    s.stdin.write(json.dumps(dict(op='serve',room=r,nets=nets)).encode()+b'\n')
    s.stdin.flush()
    line=s.stdout.readline()
    assert json.loads(line)['ready'],line
    rooms=run(dict(op='scan',nets=nets,target='127.0.0.1'))["rooms"]
    assert rooms[0]['digest']==r['digest']
    print('discovered',rooms[0]['ip'],flush=True)
    path=run(dict(op='fetch',nets=nets,room=rooms[0]))['path']
    assert lan.sha(Path(path))==r["digest"]
    print('received',path,flush=True)
finally:
    s.stdin.close()
    s.wait(timeout=5)
    print(s.returncode,s.stderr.read()[-500:])


