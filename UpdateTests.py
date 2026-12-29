import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from nacl.signing import SigningKey
from nacl.exceptions import BadSignatureError
import updater
import sign_update
import reliable_download


class Updates(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.file = self.root/"mock.exe"
        self.file.write_bytes(b"fixture")
        self.key = SigningKey.generate()
        self.tag = "v1.8.1"
        self.events = []
        for p in (patch.object(updater, "PUBLIC_KEY", self.key.verify_key.encode().hex()),
                  patch.object(updater, "target", return_value="win-x64")):
            p.start()
            self.addCleanup(p.stop)
        with patch.object(updater,"BUILD",updater.BUILD+1):
            self.envelope = sign_update.sign(self.key,self.tag,"win-x64",self.file,"测试","Test")
        self.rows = [dict(tag_name=self.tag, draft=False, prerelease=False, assets=[
            dict(name="update-win-x64.json"),dict(name="ZLauncher-win-x64.exe")])]

    def command(self, op, **more):
        with patch.object(updater,"get_json",side_effect=[self.rows,self.envelope]):
            updater.run(self.root,dict(op=op,tag=self.tag,**more),self.events.append,123,"app.exe")
        return self.events[-1]

    def test_channels_architecture(self):
        for flag in ("draft","prerelease"):
            with patch.dict(self.rows[0],{flag:True}):
                self.assertFalse(list(updater.candidates(self.rows,"win-x64",False)))
                self.assertEqual(bool(list(updater.candidates(self.rows,"win-x64",True))),flag=="prerelease")
        self.assertFalse(list(updater.candidates(self.rows,"mac-arm64",True)))

    def test_build(self):
        self.assertFalse(updater.newer(dict(tag="v1.8.0",build=updater.BUILD)))
        self.assertFalse(updater.newer(dict(tag="v1.7.1",build=updater.BUILD+1)))
        self.assertTrue(updater.newer(dict(tag="v1.8.0",build=updater.BUILD+1)))

    def test_signature(self):
        with self.assertRaises(BadSignatureError):
            updater.check_manifest({"signed":self.envelope["signed"]+"00"},self.tag,"win-x64",True)
        for tag,system in [("v1.9.0","win-x64"),(self.tag,"mac-arm64")]:
            with self.assertRaises(ValueError):
                updater.check_manifest(self.envelope,tag,system,True)

    def test_preferences(self):
        self.assertEqual(self.command("start")["state"],"offer")
        self.command("skip")
        self.assertEqual(self.command("start")["state"],"latest")
        self.assertEqual(self.command("check")["state"],"offer")
        self.command("reset")
        self.assertEqual(self.command("start")["state"],"offer")
        self.command("pref",auto=False)
        self.assertEqual(self.command("start")["state"],"prefs")

    def test_install(self):
        self.command("pref",preload=True)
        with patch.object(reliable_download,"fetch",side_effect=lambda url,path,*a,**kw:path.write_bytes(b"fixture")), \
             patch.object(updater.subprocess,"Popen") as start:
            info = self.command("start")["info"]
            start.assert_not_called()
            self.assertEqual(self.command("install")["state"],"exit")
            start.assert_called_once()
            path = self.root/(info["sha256"]+".exe")
            self.assertEqual(start.call_args.args[0],[str(path),"--update","123","app.exe"])
            path.write_bytes(b"changed")
            with self.assertRaises(ValueError):
                self.command("install")
            start.assert_called_once()

    def test_cancel(self):
        self.command("check")
        (self.root/"cancel").touch()
        with patch.object(reliable_download,"fetch",side_effect=lambda *a,**kw:kw["progress"](1,2)), \
             self.assertRaises(RuntimeError):
            self.command("download")


if __name__=="__main__":
    unittest.main()
