import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch
import world_saves as ws


class WorldTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.home = Path(self.tmp.name)
        self.game = self.home/"game"
        self.name = "世界 A"
        self.world = self.game/"saves"/self.name
        self.world.mkdir(parents=True)
        self.level = self.world/"level.dat"
        self.level.write_bytes(b"original")
        (self.world/"session.lock").touch()
        self.lib = ws.Library(self.game,self.home)

    def test_auto_retention(self):
        with patch.object(ws,"HOME",self.home):
            ws.before_launch(self.game)
            self.assertFalse(self.lib.snapshots(self.name))
            self.lib.execute("on")
            self.lib.execute("backup",self.name)
            for i in range(5):
                self.level.write_bytes(b"x"*(i+1))
                ws.before_launch(self.game)
            saved = self.lib.snapshots(self.name)
            self.assertEqual(len(saved),4)
            ws.before_launch(self.game)
            self.assertEqual(saved,self.lib.snapshots(self.name))
            self.lib.execute("off")
            self.level.write_bytes(b"x"*100)
            ws.before_launch(self.game)
            self.assertEqual(saved,self.lib.snapshots(self.name))

    def test_restore(self):
        original=self.lib.execute("backup",self.name)["rows"][0]["backups"][0]["id"]
        self.level.write_bytes(b"new")
        self.lib.execute("restore",self.name,original)
        self.assertEqual(self.level.read_bytes(),b"original")
        self.assertFalse((self.world/"session.lock").exists())
        recent=self.lib.snapshots(self.name)[0]
        self.assertTrue(recent.name.startswith("before-"))
        self.level.unlink()
        self.world.rmdir()
        self.assertEqual(self.lib.execute("list")["rows"][0]["date"],"")
        self.lib.execute("restore",self.name,recent.name)
        self.assertEqual(self.level.read_bytes(),b"new")

    def test_unsafe_or_corrupt(self):
        self.lib.execute("backup",self.name)
        archive=self.lib.snapshots(self.name)[0]
        with zipfile.ZipFile(archive,"a") as z:
            z.writestr("../bad",b"test")
        with self.assertRaises(ValueError):
            self.lib.execute("restore",self.name,archive.name)
        archive.write_bytes(b"damaged")
        with self.assertRaises(zipfile.BadZipFile):
            self.lib.execute("restore",self.name,archive.name)
        self.assertEqual(self.level.read_bytes(),b"original")
        self.assertFalse((self.world.parent/"bad").exists())

    def test_isolation(self):
        other=self.home/"other"
        other.mkdir()
        self.lib.execute("backup",self.name)
        self.assertFalse(ws.Library(other,self.home).execute("list")["rows"])
        with self.assertRaises(ValueError):
            self.lib.execute("restore","../other","any")


if __name__=="__main__":
    unittest.main()
