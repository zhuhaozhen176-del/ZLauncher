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
