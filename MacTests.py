import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch
import mac_launcher as app


class MacTests(unittest.TestCase):
    def test_ui(self):
        html = app.page()
        self.assertIn('pywebviewready', html)
        self.assertIn('window.pywebview.api.send', html)
        self.assertNotIn('Windows x64', html)

    def test_room_roundtrip(self):
        import lan, threading, ipaddress, socket, mac_instances
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            folder = home / "versions/1.20.1"
            folder.mkdir(parents=True)
            (folder/"1.20.1.json").write_text('{"id":"1.20.1"}')
            (folder/"1.20.1.jar").touch()
            for name in ("mods","assets","libraries","saves"):
                (home/name).mkdir()
            (home/"mods/demo.jar").write_bytes(b"test")
            (home/"saves/private").touch()
            with socket.socket() as sock:
                sock.bind(("127.0.0.1",0))
                port=sock.getsockname()[1]
            with patch.object(lan,"CACHE",home/"cache"), patch.object(lan,"PORT",port):
                info = lan.prepare(home,home,"1.20.1")
                room = dict(info, player="Host", ticket="1"*32, port=25565)
                nets = [ipaddress.IPv4Interface("127.0.0.1/8")]
                stop, ready = threading.Event(), threading.Event()
                worker = threading.Thread(target=lan.serve,args=(room,nets,stop,ready.set),daemon=True)
                worker.start()
                try:
                    self.assertTrue(ready.wait(5))
                    found = lan.scan(nets,"127.0.0.1")[0]
                    file = lan.fetch(found,nets,home/"incoming")
                    imported = mac_instances.import_zip(file,home/"guest",found)
                    game = Path(imported["gameDir"])
                    self.assertEqual(lan.mods(game),found["modhash"])
                    self.assertFalse((game/"saves").exists())
                    self.assertEqual(mac_instances.import_zip(file,home/"local")["version"],"1.20.1")
                finally:
                    stop.set()
                    worker.join(2)
            for loader in ("fabric","forge","neoforge"):
                with patch.object(app.install_loader,"install",return_value={"version":"custom"}) as install:
                    profile=mac_instances.create(home,home,"1.20.1","Game",loader,"0.1","")
                    self.assertEqual(install.call_args.args[3],loader)
                    self.assertTrue(Path(profile["gameDir"]).is_dir())

    def test_profile(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            session = app.Session(home)
            session.window = Mock()
            session.dispatch(dict(cmd="setName", name="Alex"))
            session.dispatch(dict(cmd="setLang", en=True))
            self.assertEqual(app.Session(home).cfg["name"], "Alex")
            self.assertEqual(app.Session(home).cfg["lang"], "en")
            root = home / "minecraft"
            folder = root / "versions" / "1.20.1"
            folder.mkdir(parents=True)
            (folder / "1.20.1.json").write_text(json.dumps({
                "id": "1.20.1", "javaVersion": {"majorVersion": 17, "component": "java-runtime-gamma"}
            }))
            session.scan()
            self.assertEqual(session.state()["version"], "1.20.1")
            with patch.object(app.launcher.sys, "platform", "darwin"), \
                 patch.object(Path, "home", return_value=home), \
                 patch.object(app.mc.runtime, "get_executable_path", return_value=app.sys.executable), \
                 patch.object(app.mc.command, "get_minecraft_command", return_value=["java", "-cp", "", "main"]), \
                 patch.object(app.mc.natives, "extract_natives"), \
                 patch.object(app.launcher.subprocess, "call", return_value=0) as call:
                session.work("launch")
                self.assertEqual(session.status, "Minecraft exit: 0")
                self.assertIn("-XstartOnFirstThread", call.call_args.args[0])


if __name__ == "__main__":
    unittest.main()
