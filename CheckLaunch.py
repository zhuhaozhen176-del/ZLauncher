import sys,os,json
from pathlib import Path
sys.path.insert(0,str(Path.cwd()/'payload'))
import launcher,lan
p=next(Path("test-output").glob("game-*")).resolve()
root=p/".minecraft"
game=p/"game"
v="fabric-loader-0.19.3-1.20.1"
info=json.loads(next(Path("lan-packs").glob("*.json")).read_text())
assert lan.mods(game)==info["modhash"]
launcher.ensure_java=lambda *a: Path("javaw.exe")
launcher.minecraft_launcher_lib.natives.extract_natives=lambda *a:None
launcher.subprocess.call=lambda cmd,cwd: print('join:',cmd[-2:],'helper:',[x for x in cmd if 'fabric.addMods' in x])
launcher.launch(root,v,'Guest',4096,game_directory=game,lan="192.168.1.3:50976")
import tempfile
with tempfile.TemporaryDirectory() as t:
    lan.BASE=launcher.BASE=Path(t)
    helper=lan.offline_helper(root,game,v)
    print(helper)
    launcher.launch(root,v,'Host',4096,game_directory=game,lan_helper=True)

