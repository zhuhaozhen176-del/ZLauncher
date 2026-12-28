"""Exercise real urllib redirect handling with an in-memory HTTPS transport."""
from email.message import Message
import hashlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import urllib.request
from urllib.response import addinfourl
import zipfile

import install_mrpack as pack

API = "https://api.curseforge.com/v1/"
PAGE = "https://www.curseforge.com/minecraft/mc-mods/example/download/12345"
URL = "https://edge.forgecdn.net/files/9988/100/example.jar?token=private"
KEY = "dummy-credential"


class CurseForgeTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.game = Path(folder.name)
        self.target = self.game / "mods/example.jar"
        config = self.game / "config/missing_mods_checker.json"
        config.parent.mkdir()
        config.write_text(json.dumps([dict(destination="mods", pattern="example.jar", url=PAGE)]))
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, "w") as jar:
            jar.writestr("data", b"test")
        self.jar = buf.getvalue()
        self.file = dict(id=12345, modId=99, gameId=432, fileName="example.jar", isAvailable=True,
                         fileLength=len(self.jar), downloadUrl=URL,
                         hashes=[dict(algo=1, value=hashlib.sha1(self.jar).hexdigest())])
        self.mod = dict(id=99, gameId=432, slug="example", isAvailable=True, allowModDistribution=True)
        self.calls = []
        self.redirects = {}
        self.denied = None
        self.data = self.jar
        for p in (patch.dict(pack.os.environ, ZLAUNCHER_CURSEFORGE_API_KEY=KEY),
                  patch.object(pack, "verify_public_host"), patch.object(pack.time, "sleep"),
                  patch.object(urllib.request.HTTPSHandler, "https_open", lambda _, req: self.send(req))):
            p.start()
            self.addCleanup(p.stop)

    def send(self, req):
        url = req.full_url
        self.calls.append((url, dict((k.lower(), v) for k, v in req.header_items()), req.data))
        headers = Message()
        status = 200
        if url == self.denied:
            status, content = 403, KEY.encode()
        elif url in self.redirects:
            headers["Location"] = self.redirects[url]
            status, content = 302, b""
        elif url.startswith(API):
            content = json.dumps({"data": [self.file if url.endswith("/files") else self.mod]}).encode()
        else:
            content = self.data
        response = addinfourl(io.BytesIO(content), headers, url, status)
        response.msg = "test"
        return response

    def run_import(self):
        external = pack.external_curseforge_files(self.game)
        if external:
            opener = urllib.request.build_opener(pack.CurseForgeRedirect())
            for item in pack.resolve_curseforge_files(external):
                pack.download_curseforge_file(*item, self.game, opener)

    def test_key_only_at_api(self):
        final = URL.replace("edge.", "mediafilez.")
        self.redirects[URL] = final
        self.run_import()
        self.assertEqual(self.target.read_bytes(), self.jar)
        self.assertEqual([c[0] for c in self.calls], [API+"mods/files", API+"mods", URL, final])
        self.assertEqual(json.loads(self.calls[0][2]), {"fileIds": [12345]})
        self.assertEqual(json.loads(self.calls[1][2]), {"modIds": [99]})
        for url, headers, _ in self.calls:
            self.assertEqual(headers.get("x-api-key"), KEY if url.startswith(API) else None)

    def test_no_key_and_local_copy(self):
        pack.os.environ.pop("ZLAUNCHER_CURSEFORGE_API_KEY")
        with self.assertRaises(RuntimeError):
            self.run_import()
        self.target.parent.mkdir()
        self.target.write_bytes(self.jar)
        self.run_import()
        self.assertFalse(self.calls)

    def test_restrictions(self):
        for record, field, value in [(self.mod, "allowModDistribution", False),
                                     (self.mod, "allowModDistribution", None),
                                     (self.mod, "isAvailable", False), (self.file, "isAvailable", False),
                                     (self.mod, "slug", "other"), (self.file, "fileName", "bad.jar"),
                                     (self.file, "gameId", 1), (self.file, "id", 789),
                                     (self.file, "downloadUrl", None), (self.file, "hashes", []),
                                     (self.file, "downloadUrl", URL.replace("edge.", "bad."))]:
            with self.subTest(field=field), patch.dict(record, {field: value}):
                with self.assertRaises((RuntimeError, ValueError)):
                    self.run_import()
                self.assertFalse(self.target.exists())
                self.assertTrue(all(url.startswith(API) for url, *_ in self.calls))

    def test_redirects(self):
        for src, dest in [(API+"mods/files", URL), (API+"mods", API+"other"),
                          (URL, "https://bad.invalid/file")]:
            self.calls.clear()
            self.redirects = {src: dest}
            with self.assertRaises(RuntimeError) as error:
                self.run_import()
            self.assertNotIn(dest, [c[0] for c in self.calls])
            self.assertNotIn(KEY, str(error.exception))
            self.assertNotIn("private", str(error.exception))

    def test_http_denied(self):
        for self.denied in (API+"mods/files", API+"mods", URL):
            self.calls.clear()
            with self.assertRaisesRegex(RuntimeError, "403") as error:
                self.run_import()
            self.assertNotIn(KEY, str(error.exception))
            self.assertNotIn("private", str(error.exception))
            self.assertEqual(self.calls[-1][0], self.denied)
            self.assertEqual(sum(url == self.denied for url, *_ in self.calls), 1)
            self.assertFalse(self.target.exists())

    def test_corrupt(self):
        for self.data in (self.jar[:-1], self.jar+b"x", b"x"+self.jar[1:]):
            with self.assertRaises(RuntimeError):
                self.run_import()
            self.assertFalse(self.target.exists())
            self.assertFalse(self.target.with_suffix(".jar.part").exists())


if __name__ == "__main__":
    unittest.main()
