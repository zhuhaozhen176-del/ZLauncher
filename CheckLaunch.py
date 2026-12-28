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
from unittest.mock import MagicMock
launcher.subprocess.Popen=MagicMock()
launcher.launch(root,v,"Guest",4096,game_directory=game,lan="192.168.1.3:50976",
                identity=dict(name="Guest",uuid="0"*32,token="fake-session",xuid="",expires=9999999999))
cmd=launcher.subprocess.Popen.call_args.args[0]
assert "fake-session" not in cmd and "Z_AUTH_PIPE" in cmd
assert cmd[-2:]==["--quickPlayMultiplayer","192.168.1.3:50976"]
