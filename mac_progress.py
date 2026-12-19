"""Small, throttled progress messages independent of the full launcher state."""
import json
import threading
import time


class Cancelled(Exception):
    pass


class Progress:
    def __init__(self, window, lang, action, name):
        self.send = window.evaluate_js
        self.en = lang == "en"
        self.lock = threading.RLock()
        self.stop = threading.Event()
        self.committing = False
        self.last = 0
        self.maximum = 0
        self.phase = ""
        self.percent = None
        self.title = (self.tr("正在下载", "Downloading") if action == "officialDownload"
                      else self.tr("正在创建实例", "Creating instance")) + " · " + name
        self.show(self.tr("正在准备…", "Preparing…"))

    def tr(self, zh, en):
        return en if self.en else zh

    def check(self):
        if self.stop.is_set():
            raise Cancelled()

    def cancel(self):
        with self.lock:
            if not self.committing:
                self.stop.set()
                self.show(self.tr("正在取消，等待当前文件或安装步骤结束…",
                                  "Cancelling after the current file or installation step…"))

    def show(self, detail, percent=None, state="running", throttle=False):
        with self.lock:
            now = time.monotonic()
            if throttle and now - self.last < .12:
                return
            if self.stop.is_set() and not self.committing and state == "running":
                percent = None
                detail = self.tr("正在取消，等待当前文件或安装步骤结束…",
                                 "Cancelling after the current file or installation step…")
            self.last = now
            if percent is not None:
                self.percent = max(self.percent or 0, percent)
                percent = self.percent
            payload = dict(title=self.title, detail=detail, percent=percent, state=state,
                           stopping=self.stop.is_set(), canCancel=not self.committing and not self.stop.is_set())
            self.send("window.__ztask(" + json.dumps(payload) + ")")

    def commit(self):
        with self.lock:
            self.check()
            self.committing = True
            self.show(self.tr("正在登记实例和版本…", "Saving launcher settings…"), 99)

    def finish(self, state, detail):
        self.committing = True
        self.title = {"error": self.tr("操作失败","Operation failed"),
                      "cancelled": self.tr("已取消","Cancelled"),
                      "success": self.tr("已完成","Completed")}[state]
        self.show(detail, 100 if state == "success" else None, state)

    def callbacks(self):
        # minecraft-launcher-lib 8.0 sends the last zero-based index to setMax
        # and completed item counts to setProgress. Weight phases, not bytes.
        stages = {
            "Download Libraries": (0, 25, self.tr("游戏依赖","Libraries")),
            "Download Assets": (25, 75, self.tr("游戏资源","Assets")),
            "Install java runtime": (80, 98, self.tr("Java 运行环境","Java runtime")),
        }

        def status(text):
            self.check()
            if text in stages:
                self.phase = text
                self.maximum = 0
                self.show(stages[text][2] + "…")
            elif text.startswith("Download ") and text.endswith(".jar") and self.phase == "Download Assets":
                self.show(self.tr("正在下载游戏本体…","Downloading game client…"))
            elif text == "Installation complete":
                self.show(self.tr("正在检查版本…","Checking version…"), 98)

        def maximum(value):
            self.check()
            self.maximum = max(1, int(value) + 1)

        def progress(done):
            self.check()
            if self.phase in stages and self.maximum:
                lo, hi, label = stages[self.phase]
                done = min(self.maximum, max(0, int(done)))
                self.show(f"{label} · {done} / {self.maximum}",
                          lo + (hi - lo) * done // self.maximum, throttle=done != self.maximum)

        return dict(setStatus=status, setMax=maximum, setProgress=progress)
