from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import java_runtime
import launcher


class JavaRuntimeTests(unittest.TestCase):
    def test_game_metadata_selects_java_25_for_26_3(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as temporary:
            root = Path(temporary)
            version_dir = root / "versions" / "26.3"
            version_dir.mkdir(parents=True)
            (version_dir / "26.3.json").write_text(
                '{"id":"26.3","javaVersion":{"majorVersion":25}}', encoding="utf-8")
            self.assertEqual(launcher.selected_java_major(root, "26.3"), 25)

    def test_first_install_then_reuse_without_network(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as temporary:
            base = Path(temporary)

            def fake_download(_url, destination, _checksum, _size):
                destination.write_bytes(b"test archive")

            def fake_extract(_archive, folder):
                java = folder / "test-jre" / "bin" / "java.exe"
                java.parent.mkdir(parents=True)
                java.write_bytes(b"test executable")

            def fake_installed(folder, _major):
                candidate = folder / "test-jre" / "bin" / "java.exe"
                return candidate if candidate.is_file() else None

            with patch.object(java_runtime, "_official_package", return_value=("https://example.org/java.zip", "a" * 64, 12)) as metadata, \
                 patch.object(java_runtime, "_download", side_effect=fake_download) as download, \
                 patch.object(java_runtime, "_extract", side_effect=fake_extract), \
                 patch.object(java_runtime, "_installed_java", side_effect=fake_installed):
                first = java_runtime.ensure_java(base, 25)
                second = java_runtime.ensure_java(base, 25)
                self.assertEqual(first, second)
                self.assertTrue(first.is_file())
                self.assertTrue((base / "runtimes" / "java25.zip").is_file())
                metadata.assert_called_once()
                download.assert_called_once()

    def test_failed_download_does_not_publish_runtime(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as temporary:
            base = Path(temporary)
            with patch.object(java_runtime, "_official_package", return_value=("https://example.org/java.zip", "a" * 64, 12)), \
                 patch.object(java_runtime, "_download", side_effect=RuntimeError("network failed")):
                with self.assertRaisesRegex(RuntimeError, "network failed"):
                    java_runtime.ensure_java(base, 25)
            self.assertFalse((base / "runtimes" / "unpacked-25").exists())
            self.assertFalse((base / "runtimes" / "java25.zip").exists())


if __name__ == "__main__":
    unittest.main(verbosity=2)
