import tempfile,sys,json
from pathlib import Path
sys.path.insert(0,str(Path("payload").resolve()))
import lan,launcher
with tempfile.TemporaryDirectory() as t:
    root=Path(t)
    lan.CACHE=root/'cache'
    game=root/'game'
    for n in ('mods','saves','logs','config'): (game/n).mkdir(parents=True)
    for n in ('mods/m.jar','saves/test','logs/test','config/token.txt','mods/b.jar.disabled'): (game/n).write_bytes(b'xx')
    v='1.18.2'
    d=root/'versions'/v
    d.mkdir(parents=True)
    (d/(v+'.json')).write_text('{"id":"1.18.2"}')
    a=lan.prepare(root,game,v)
    assert lan.prepare(root,game,v)['cached']
    (game/'mods/m.jar').write_bytes(b'yy')
    b=lan.prepare(root,game,v)
    assert a['digest']!=b['digest'] and a['modhash']!=b['modhash'] and b['count']==1
    with lan.zipfile.ZipFile(b['path']) as z: assert z.namelist()==['.minecraft/versions/1.18.2/1.18.2.json','instance/mods/m.jar']
    from unittest.mock import MagicMock
    launcher.BASE=root
    (root/"ZAccountBootstrap.jar").touch()
    launcher.ensure_platform_files=lambda *a:None
    launcher.ensure_java=lambda *a:Path('java')
    launcher.minecraft_launcher_lib.command.get_minecraft_command=lambda *a:['java','-cp','','Main','--accessToken','Z_AUTH_PIPE']
    launcher.minecraft_launcher_lib.natives.extract_natives=lambda *a:None
    launcher.verify_local_files=lambda *a:None
    launcher.subprocess.Popen=MagicMock()
    launcher.os.environ["ZLAUNCHER_CURSEFORGE_API_KEY"] = "test-key"
    for v in ('1.17.1','1.18.2','1.19.4','1.20.1','1.21.1','26.3'):
        d=root/'versions'/v
        d.mkdir(exist_ok=True)
        (d/(v+'.json')).write_text(json.dumps(dict(id=v,mainClass="Main")))
        try:
            launcher.launch(root,v,'Test',4096,identity=dict(name='Test',uuid='0'*32,xuid='',token='fixture',expires=9999999999),game_directory=game,lan='192.168.1.2:50123')
            assert v!='1.17.1'
            assert "ZLAUNCHER_CURSEFORGE_API_KEY" not in launcher.subprocess.Popen.call_args.kwargs["env"]
            args=launcher.subprocess.Popen.call_args.args[0]
            assert args[args.index("Z_AUTH_PIPE")+1:]==(['--server','192.168.1.2','--port','50123'] if v in ('1.18.2','1.19.4') else ['--quickPlayMultiplayer','192.168.1.2:50123'])
        except ValueError:
            assert v=='1.17.1'
print('PASS')

