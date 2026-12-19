import hashlib
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import requests
sys.path.insert(0, str(Path(__file__).resolve().parent))
import reliable_download


class Response:
    def __init__(self, status, chunks, headers=None):
        self.status_code = status
        self.url = "https://example.invalid/file"
        self.headers = headers or {}
        self.chunks = chunks

    def __enter__(self): return self
    def __exit__(self, *_): return False
    def raise_for_status(self): pass

    def iter_content(self, chunk_size):
        for chunk in self.chunks:
            if isinstance(chunk, Exception):
                raise chunk
            yield chunk


class Session:
    def __init__(self, responses):
        self.responses = iter(responses)
        self.headers = []

    def get(self, _url, headers, **_kwargs):
        self.headers.append(headers)
        return next(self.responses)


class ReliableDownloadTests(unittest.TestCase):
    def test_network_interruption_resumes_verified_file(self):
        content = b"alpha-beta-gamma"
        session = Session([
            Response(200, [content[:6], requests.ConnectionError("lost")]),
            Response(206, [content[6:]], {"Content-Range": f"bytes 6-{len(content)-1}/{len(content)}"}),
        ])
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as folder, patch.object(reliable_download.time, "sleep"):
            target = Path(folder) / "item.jar"
            reliable_download.fetch("https://example.invalid/file", target,
                                    {"sha256": hashlib.sha256(content).hexdigest()},
                                    expected_size=len(content), session=session)
            self.assertEqual(target.read_bytes(), content)
            self.assertFalse((Path(folder) / "item.jar.part").exists())
            self.assertEqual(session.headers[1]["Range"], "bytes=6-")

    def test_bad_digest_never_publishes(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).resolve().parent) as folder, patch.object(reliable_download.time, "sleep"):
            target = Path(folder) / "bad.jar"
            session = Session([Response(200, [b"bad"])])
            with self.assertRaises(reliable_download.DownloadError):
                reliable_download.fetch("https://example.invalid/file", target,
                                        {"sha1": hashlib.sha1(b"good").hexdigest()},
                                        session=session, attempts=1)
            self.assertFalse(target.exists())


if __name__ == "__main__":
    unittest.main()
