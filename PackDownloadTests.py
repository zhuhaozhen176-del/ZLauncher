import hashlib
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
import urllib.error

sys.path.insert(0, str(Path(__file__).resolve().parent))
import install_mrpack


class Response:
    url = "https://cdn.modrinth.com/data/item.jar"

    def __init__(self, content, status=200, headers=None, fail=False):
        self.content = content
        self.offset = 0
        self.status = status
        self.headers = headers or {}
        self.fail = fail

    def __enter__(self): return self
    def __exit__(self, *_): return False

    def read(self, _size):
        if self.offset >= len(self.content):
            if self.fail:
                self.fail = False
                raise urllib.error.URLError("network lost")
            return b""
        piece = self.content[self.offset:]
        self.offset = len(self.content)
        return piece


class Opener:
    def __init__(self, responses):
        self.responses = iter(responses)
        self.ranges = []

    def open(self, request, timeout):
        self.ranges.append(request.get_header("Range"))
        return next(self.responses)


class PackDownloadTests(unittest.TestCase):
    def test_modrinth_file_resumes_after_network_loss(self):
        data = b"first-second"
        item = {"path": "mods/item.jar", "fileSize": len(data),
                "hashes": {"sha1": hashlib.sha1(data).hexdigest()},
                "downloads": ["https://cdn.modrinth.com/data/item.jar"]}
        opener = Opener([Response(data[:6], fail=True),
                         Response(data[6:], 206, {"Content-Range": f"bytes 6-{len(data)-1}/{len(data)}"})])
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as folder, \
                patch.object(install_mrpack, "verify_public_host"), \
                patch.object(install_mrpack.time, "sleep"):
            size = install_mrpack.download_file(item, Path(folder), opener)
            self.assertEqual(size, len(data))
            self.assertEqual((Path(folder) / "mods" / "item.jar").read_bytes(), data)
            self.assertEqual(opener.ranges, [None, "bytes=6-"])


if __name__ == "__main__":
    unittest.main()
