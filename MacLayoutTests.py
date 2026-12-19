"""Exercise the actual WKWebView layout without starting Minecraft."""
import json
from pathlib import Path
import tempfile
import webview
from mac_launcher import Session, page


def run(window, state, results):
    try:
        window.events.loaded.wait(15)
        test = Path("LibraryLayoutTests.js").read_text(encoding="utf-8")
        window.evaluate_js("window.testState=" + json.dumps(state))
        results.append(window.evaluate_js(test))
    finally:
        window.destroy()


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        state = Session(Path(tmp)).state()
        results = []
        window = webview.create_window("ZLauncher test", html=page(), width=960, height=600)
        webview.start(run, (window, state, results), gui="cocoa")
        print(results)
        assert results and results[0].startswith("PASS")
