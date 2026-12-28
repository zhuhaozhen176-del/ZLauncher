"""Exercise WKWebView, the live JS bridge and the installer against a local HTTP fixture."""
import hashlib
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import tempfile
import threading
import time
import traceback

import webview
from mac_launcher import Bridge, Session, page

client = b"ZLauncher offline integration test\n" * 8192
resumed = threading.Event()
received = threading.Event()
release = threading.Event()


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path != "/test.jar":
            self.send_error(404)
            return
        received.set()
        if not self.headers.get("Range"):
            self.send_response(200)
            self.send_header("Content-Length", str(len(client)))
            self.end_headers()
            self.wfile.write(client[:65536])
            return
        assert self.headers["Range"] == "bytes=65536-"
        resumed.set()
        self.send_response(206)
        self.send_header("Content-Range", f"bytes 65536-{len(client)-1}/{len(client)}")
        self.send_header("Content-Length", str(len(client)-65536))
        self.end_headers()
        self.wfile.write(client[65536:66560])
        release.wait(10)
        self.wfile.write(client[66560:])


def run(session, results):
    window = session.window
    js = window.evaluate_js

    def wait(expression):
        for _ in range(100):
            if js(expression):
                return
            time.sleep(.08)
        raise AssertionError((expression, session.status, js("document.getElementById('taskDetail').textContent")))

    try:
        assert window.events.loaded.wait(15)
        wait("document.querySelector('#offRows tr') !== null")
        js("document.querySelector('[data-page=library]').click()")
        js("document.querySelector('#offRows tr').click()")
        wait("!document.getElementById('offDownloadBtn').disabled")
        js("document.getElementById('offDownloadBtn').click()")
        wait("document.getElementById('downloadConfirm').offsetHeight > 0")
        assert "1.20.1" in js("document.getElementById('taskTitle').textContent")
        js("document.getElementById('downloadBack').click()")
        assert not received.is_set()
        js("document.getElementById('offDownloadBtn').click();document.getElementById('downloadConfirm').click()")
        assert received.wait(10), session.status
        wait("document.getElementById('taskCancel').offsetHeight > 0 && !document.getElementById('taskCancel').disabled")
        assert resumed.wait(10), session.status
        release.set()
        wait("document.getElementById('taskClose').offsetHeight > 0")
        assert js("document.getElementById('taskPercent').textContent") == "100%", session.status
        assert (session.home/"minecraft/versions/1.20.1/1.20.1.jar").read_bytes() == client
        js("document.getElementById('taskClose').click()")
        print("PASS WKWebView click, cancel, confirm, interrupted HTTP transfer and Range resume, modal progress and file verification")
        js("window.testState=" + json.dumps(session.state()))
        world=session.home/"minecraft"/"saves"/"Test world"
        world.mkdir(parents=True)
        (world/"level.dat").write_bytes(b"test world")
        js("document.querySelector('[data-page=worlds]').click()")
        wait("document.querySelector('#worldRows button') !== null")
        js("document.querySelector('#worldRows button').click()")
        wait("document.querySelector('#worldRows option') !== null")
        assert js("document.getElementById('page-worlds').scrollWidth<=document.getElementById('page-worlds').clientWidth+1")
        print("PASS macOS worlds and snapshot")
        js("document.querySelector('[data-page=lan]').click()")
        assert js("document.getElementById('macHost').offsetHeight>0")
        js("""(function(){
          const s=window.testState;
          s.busy=true;s.lan.running='1.20.1';s.lan.port=49823;
          s.rooms=[{player:'Host',ip:'192.168.1.12',port:50000,count:128,mc:'1.20.1',code:'ABCD012345'}];
          window.__zstate(s);
        })()""")
        assert js("""(function(){
          const el=id=>document.getElementById(id);
          return el('macPort').value==='49823' && !el('macPublish').disabled &&
            !el('macStart').offsetHeight && el('macRooms').firstChild.disabled &&
            el('page-lan').scrollWidth<=el('page-lan').clientWidth+1 &&
            el('macPublish').getBoundingClientRect().bottom<=innerHeight;
        })()""")
        print("PASS LAN host controls, port autofill, room list and small window")
        js("window.testState=" + json.dumps(session.state()))
        results.append(js(Path("LibraryLayoutTests.js").read_text(encoding="utf-8")))
    except Exception:
        traceback.print_exc()
    finally:
        release.set()
        window.destroy()


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp, ThreadingHTTPServer(("127.0.0.1",0), Handler) as server:
        threading.Thread(target=server.serve_forever,daemon=True).start()
        session = Session(Path(tmp))
        session.catalog = [dict(id="1.20.1", type="release", time="", local="")]
        version = session.home/"minecraft/versions/1.20.1"
        version.mkdir(parents=True)
        (version/".z-downloading").touch()
        (version/"1.20.1.json").write_text(json.dumps({
            "id":"1.20.1","libraries":[],
            "downloads":{"client":{"url":f"http://127.0.0.1:{server.server_port}/test.jar",
                                   "sha1":hashlib.sha1(client).hexdigest()}}
        }))
        results = []
        session.window = webview.create_window("ZLauncher test", html=page(), width=960, height=600,
                                                js_api=Bridge(session))
        webview.start(run, (session, results), gui="cocoa")
        print(results)
        assert results and results[0].startswith("PASS")
