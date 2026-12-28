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
                    # Suppress all UDP replies. The TCP query must yield the same room.
                    def drop_udp(r,w,x,timeout):
                        threading.Event().wait(timeout)
                        return [],[],[]
                    with patch("select.select",side_effect=drop_udp):
                        fallback = lan.scan(nets,"127.0.0.1")[0]
                    self.assertEqual(found, fallback)
                    with self.assertRaises(ValueError):
                        lan.scan(nets,"192.168.1.1")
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

    def test_progress(self):
        with tempfile.TemporaryDirectory() as tmp:
            home=Path(tmp)
            app_session=app.Session(home)
            app_session.window=Mock()
            app_session.selected="1.20.1"
            app_session.catalog=[dict(id="1.20.1")]
            def start(action):
                app_session.progress=app.Progress(app_session.window,"en",action,"1.20.1")
                app_session.busy=True
                app_session.window.evaluate_js.reset_mock()
            def messages():
                return [json.loads(c.args[0].split("(",1)[1][:-1])
                        for c in app_session.window.evaluate_js.call_args_list
                        if c.args[0].startswith("window.__ztask(")]
            def install(version,root,callback):
                v=root/"versions"/version
                (v/(version+".json")).write_text('{"id":"1.20.1"}')
                for phase in ["Download Libraries","Download Assets","Install java runtime"]:
                    callback["setStatus"](phase)
                    callback["setMax"](2)
                    callback["setProgress"](3)
                (v/(version+".jar")).write_bytes(b"test")
            start("officialDownload")
            with patch.object(app.mc.install,"install_minecraft_version",side_effect=install):
                app_session.work("officialDownload")
            self.assertEqual([m["percent"] for m in messages() if m["percent"] is not None],[25,75,98,99,100])
            self.assertFalse(app_session.busy)
            start("createInstance")
            app_session.dispatch({"cmd":"cancelOp"})
            app_session.work("createInstance",dict(parent=home/"instances"))
            self.assertEqual(messages()[-1]["state"],"cancelled")
            self.assertFalse(list((home/"instances").iterdir()))
            start("createInstance")
            app_session.work("createInstance",dict(parent=home/"instances"))
            self.assertEqual(messages()[-1]["state"],"success")
            self.assertIn(98,[m["percent"] for m in messages()])
            start("officialDownload")
            with patch.object(app.mc.install,"install_minecraft_version",side_effect=OSError("no network")):
                app_session.work("officialDownload")
            self.assertEqual(messages()[-1]["state"],"error")
            self.assertNotIn(100,[m["percent"] for m in messages()])

    def test_live_game(self):
        import socket, os, threading
        with tempfile.TemporaryDirectory() as tmp, socket.socket() as listener:
            listener.bind(("0.0.0.0",0))
            listener.listen()
            port = listener.getsockname()[1]
            session = app.Session(Path(tmp))
            session.window = Mock()
            session.busy = True
            proc = Mock(pid=os.getpid())
            proc.poll.return_value = None
            session.running = (proc,Path(tmp),Path(tmp),"1.20.1","Alex")
            session.account={"game":{"name":"Alex"}}
            session.cfg["name"] = "Other"
            self.assertTrue(session.listening(proc,port))
            ready = threading.Event()
            with patch("mac_rooms.lan.prepare",return_value={"digest":"a"*64}), patch.object(session,"publish",side_effect=lambda p: ready.set()) as publish:
                session.dispatch(dict(cmd="publish",port=str(port)))
                self.assertTrue(ready.wait(4))
                publish.assert_called_once_with(port)
                self.assertEqual(session.host["player"],"Alex")
                session.game_line("Stopping server")
                self.assertIsNone(session.host)
                self.assertIsNotNone(session.running)
                listener.close()
                self.assertFalse(session.listening(proc,port))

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
                "id": "1.20.1", "mainClass":"main", "javaVersion": {"majorVersion": 17, "component": "java-runtime-gamma"}
            }))
            session.scan()
            self.assertEqual(session.state()["version"], "1.20.1")
            with patch.object(app.launcher.sys, "platform", "darwin"), \
                 patch.object(Path, "home", return_value=home), \
                 patch.object(app.mc.runtime, "get_executable_path", return_value=app.sys.executable), \
                 patch.object(app.mc.command, "get_minecraft_command", return_value=["java", "-cp", "", "main", "--accessToken", "Z_AUTH_PIPE"]), \
                 patch.object(app.mc.natives, "extract_natives"), \
                 patch.object(app.launcher.subprocess, "Popen") as call:
                proc = call.return_value.__enter__.return_value
                proc.stdout = []
                proc.wait.return_value = 0
                session.account={"game":dict(name="Alex", expires=9999999999, uuid="0"*32, token="test", xuid="")}
                session.work("launch")
                self.assertEqual(session.status, "Minecraft exit: 0")
                self.assertIn("-XstartOnFirstThread", call.call_args.args[0])


if __name__ == "__main__":
    unittest.main()
