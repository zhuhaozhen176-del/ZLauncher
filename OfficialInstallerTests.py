import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parent))
import install_official


class OfficialInstallerTests(unittest.TestCase):
    def test_download_builds_complete_zip_and_blocks_duplicate(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as temporary:
            library = Path(temporary)
            version = "1.20.1"
            jar = b"client jar"
            asset = b"asset content"
            asset_hash = hashlib.sha1(asset).hexdigest()
            index = json.dumps({"objects": {"example": {"hash": asset_hash, "size": len(asset)}}}).encode()
            metadata = {
                "id": version,
                "downloads": {"client": {"sha1": hashlib.sha1(jar).hexdigest()}},
                "assetIndex": {"id": "test", "sha1": hashlib.sha1(index).hexdigest(),
                               "url": "https://example.invalid/index.json"},
                "assets": "test",
                "libraries": [],
            }
            metadata_bytes = json.dumps(metadata).encode()
            manifest = {"versions": [{"id": version, "url": "https://example.invalid/test.json",
                                      "sha1": hashlib.sha1(metadata_bytes).hexdigest()}]}

            def fake_install(_version, root_string, _callback, url, sha1):
                self.assertEqual(url, manifest["versions"][0]["url"])
                self.assertEqual(sha1, manifest["versions"][0]["sha1"])
                root = Path(root_string)
                folder = root / "versions" / version
                folder.mkdir(parents=True, exist_ok=True)
                (folder / (version + ".jar")).write_bytes(jar)
                (folder / (version + ".json")).write_bytes(metadata_bytes)
                (root / "libraries").mkdir()
                (root / "libraries" / "test.jar").write_bytes(b"library")
                index_dir = root / "assets" / "indexes"
                index_dir.mkdir(parents=True, exist_ok=True)
                (index_dir / "test.json").write_bytes(index)
                object_dir = root / "assets" / "objects" / asset_hash[:2]
                object_dir.mkdir(parents=True)
                (object_dir / asset_hash).write_bytes(asset)

            def fake_fetch(_url, target, _hashes, **_kwargs):
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(index if target.name == "test.json" else metadata_bytes)

            with patch.object(install_official, "get_manifest", return_value=manifest), \
                 patch.object(install_official, "fetch", side_effect=fake_fetch), \
                 patch.object(install_official.installer, "do_version_install", fake_install):
                install_official.download(version, library)
                package = library / "minecraft-1.20.1.zip"
                self.assertTrue(package.is_file())
                with ZipFile(package) as archive:
                    self.assertIn(".minecraft/versions/1.20.1/1.20.1.json", archive.namelist())
                    self.assertIn(".minecraft/assets/indexes/test.json", archive.namelist())
                    self.assertIn(".minecraft/libraries/test.jar", archive.namelist())
                with self.assertRaises(FileExistsError):
                    install_official.download(version, library)

    def test_bad_version_rejected_before_network(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as temporary:
            with patch.object(install_official, "get_manifest") as manifest:
                with self.assertRaises(ValueError):
                    install_official.download("../evil", temporary)
                manifest.assert_not_called()


if __name__ == "__main__":
    unittest.main()
