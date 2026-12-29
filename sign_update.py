"""Release maintainer tool. Supply a base64 Ed25519 seed on stdin, never in argv."""
import base64
import hashlib
import json
from pathlib import Path
import sys
from nacl.signing import SigningKey
import updater


def sign(key, tag, platform, file, zh, en):
    if platform not in updater.EXT or not updater.TAG.fullmatch(tag):
        raise ValueError("release")
    with file.open("rb") as f:
        digest = hashlib.file_digest(f, "sha256").hexdigest()
    info = dict(repo=updater.REPO, platform=platform, tag=tag, preview="-" in tag,
                build=updater.BUILD, size=file.stat().st_size, sha256=digest, zh=zh, en=en)
    envelope = {"signed": key.sign(json.dumps(info,ensure_ascii=False).encode()).hex()}
    updater.check_manifest(envelope, tag, platform, True)
    return envelope


if __name__ == "__main__":
    tag, platform, path, zh, en = sys.argv[1:]
    key = SigningKey(base64.b64decode(input().strip(),validate=True))
    envelope = sign(key, tag, platform, Path(path), zh, en)
    Path(path).with_name("update-"+platform+".json").write_text(json.dumps(envelope),encoding="utf-8")
