import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
import mod_manager
import instance_maintenance as maintenance


class FeatureTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent)
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.root = self.base / "source" / ".minecraft"
        self.game = self.base / "source" / "game"
        version_dir = self.root / "versions" / "fabric-loader-0.15-1.20.1"
        version_dir.mkdir(parents=True)
        (version_dir / "fabric-loader-0.15-1.20.1.json").write_text(
            json.dumps({"id": "fabric-loader-0.15-1.20.1", "inheritsFrom": "1.20.1"}), encoding="utf-8")
        vanilla = self.root / "versions" / "1.20.1"
        vanilla.mkdir()
        (vanilla / "1.20.1.json").write_text(json.dumps({"id": "1.20.1", "libraries": [],
            "assetIndex": {"id": "17"}}), encoding="utf-8")
        self.game.mkdir()

    def test_fabric_missing_dependency_and_conflict(self):
        folder = self.game / "mods"
        folder.mkdir()
        with zipfile.ZipFile(folder / "first.jar", "w") as jar:
            jar.writestr("fabric.mod.json", json.dumps({"id": "first", "version": "1.0",
                "depends": {"requiredlib": "*"}, "breaks": {"second": "*"}}))
        with zipfile.ZipFile(folder / "second.jar", "w") as jar:
            jar.writestr("fabric.mod.json", json.dumps({"id": "second", "version": "1.0"}))
        report = mod_manager.scan(self.root, self.game, "fabric-loader-0.15-1.20.1")
        kinds = [item["kind"] for item in report["issues"]]
        self.assertIn("缺少依赖", kinds)
        self.assertIn("冲突", kinds)
        self.assertEqual(report["minecraft"], "1.20.1")

    def test_modrinth_install_adds_required_dependency_without_network_in_test(self):
        main = {"project_id": "main", "game_versions": ["1.20.1"], "loaders": ["fabric"],
                "dependencies": [{"project_id": "helper", "dependency_type": "required"}],
                "files": [{"primary": True, "filename": "main.jar",
                           "url": "https://cdn.modrinth.com/data/main.jar", "size": 4,
                           "hashes": {"sha512": "a" * 128}}]}
        helper = {"project_id": "helper", "game_versions": ["1.20.1"], "loaders": ["fabric"],
                  "dependencies": [], "files": [{"primary": True, "filename": "helper.jar",
                  "url": "https://cdn.modrinth.com/data/helper.jar", "size": 4,
                  "hashes": {"sha512": "b" * 128}}]}
        def latest(project, _minecraft, _loader):
            return {"main": main, "helper": helper}[project]
        def fake_fetch(_url, target, _hashes, **_kwargs):
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(b"test")
        with patch.object(mod_manager, "latest_version", side_effect=latest), \
             patch.object(mod_manager, "known_projects", return_value=set()), \
             patch.object(mod_manager, "fetch", side_effect=fake_fetch), \
             patch.object(mod_manager, "disk_precheck"):
            result = mod_manager.install("main", self.root, self.game, "fabric-loader-0.15-1.20.1")
        self.assertEqual(set(result["installed"]), {"main.jar", "helper.jar"})
        self.assertTrue((self.game / "mods" / "helper.jar").is_file())

    def test_copy_export_backup_and_repair_from_local_zip(self):
        (self.root / "versions" / "1.20.1" / "1.20.1.jar").write_bytes(b"client")
        (self.root / "assets" / "indexes").mkdir(parents=True)
        (self.root / "assets" / "indexes" / "17.json").write_text('{"objects":{}}', encoding="utf-8")
        world = self.game / "saves" / "TestWorld"
        world.mkdir(parents=True)
        (world / "level.dat").write_bytes(b"world")
        parent = self.base / "copies"
        parent.mkdir()
        with patch.object(maintenance, "disk_precheck"):
            copied = maintenance.copy_instance(self.root, self.game, "fabric-loader-0.15-1.20.1", parent, "副本")
            self.assertTrue((Path(copied["gameDir"]) / "saves" / "TestWorld" / "level.dat").is_file())
            output = self.base / "export.zip"
            maintenance.export_instance(self.root, self.game, output)
            with zipfile.ZipFile(output) as archive:
                self.assertIn(".minecraft/versions/1.20.1/1.20.1.jar", archive.namelist())
                self.assertNotIn("instance/saves/TestWorld/level.dat", archive.namelist())
            saves_zip = self.base / "saves.zip"
            maintenance.backup_saves(self.game, saves_zip)
            with zipfile.ZipFile(saves_zip) as archive:
                self.assertIn("saves/TestWorld/level.dat", archive.namelist())
            (self.root / "versions" / "1.20.1" / "1.20.1.jar").unlink()
            self.assertEqual(maintenance.check(self.root, "fabric-loader-0.15-1.20.1")["count"], 1)
            library = self.base / "game-library"
            library.mkdir()
            with zipfile.ZipFile(library / "minecraft-1.20.1.zip", "w") as archive:
                archive.writestr(".minecraft/versions/1.20.1/1.20.1.json", '{"id":"1.20.1"}')
                archive.writestr(".minecraft/versions/1.20.1/1.20.1.jar", b"client")
            repaired = maintenance.repair(self.root, "fabric-loader-0.15-1.20.1", library)
            self.assertEqual(len(repaired["repaired"]), 1)
            self.assertEqual(repaired["unresolved"], [])

    def test_shared_root_is_not_copied_twice(self):
        (self.root / "mods").mkdir()
        (self.root / "mods" / "sample.jar").write_bytes(b"mod")
        parent = self.base / "shared-copies"
        parent.mkdir()
        with patch.object(maintenance, "disk_precheck"):
            copied = maintenance.copy_instance(self.root, self.root,
                "fabric-loader-0.15-1.20.1", parent, "共享目录副本")
            self.assertTrue((Path(copied["gameDir"]) / "mods" / "sample.jar").is_file())
            self.assertFalse((Path(copied["root"]) / "mods").exists())

    def test_nested_version_game_does_not_duplicate_metadata(self):
        game = self.root / "versions" / "fabric-loader-0.15-1.20.1"
        (game / "mods").mkdir()
        (game / "mods" / "nested.jar").write_bytes(b"mod")
        parent = self.base / "nested-copies"
        parent.mkdir()
        with patch.object(maintenance, "disk_precheck"):
            copied = maintenance.copy_instance(self.root, game,
                "fabric-loader-0.15-1.20.1", parent, "嵌套副本")
            self.assertTrue((Path(copied["gameDir"]) / "mods" / "nested.jar").is_file())
            self.assertFalse((Path(copied["root"]) / "versions" /
                "fabric-loader-0.15-1.20.1" / "mods").exists())


if __name__ == "__main__":
    unittest.main()
