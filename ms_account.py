"""Microsoft login for the public desktop client. Never return credentials to WebView."""
import base64
import hashlib
import json
import os
import re
import secrets
import sys
import time
import webbrowser
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from urllib.parse import urlencode, urlsplit, parse_qs

sys.path.insert(0, str(Path(__file__).resolve().parent))
import requests

CLIENT = "9c225b99-6460-4c60-b5de-0c47a6b1db6c"
AUTH = "https://login.microsoftonline.com/consumers/oauth2/v2.0/"
MC = "https://api.minecraftservices.com/"
SCOPE = "XboxLive.signin offline_access"


class LoginError(Exception):
    pass


def authorize():
    verifier = secrets.token_urlsafe(48)
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).decode().rstrip("=")
    state = secrets.token_urlsafe(32)
    result = []

    class Callback(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def setup(self):
            self.request.settimeout(3)
            super().setup()

        def do_GET(self):
            url = urlsplit(self.path)
            query = parse_qs(url.query)
            valid = (self.headers.get("Host") == host and url.path == "/" and
                     not url.netloc and query.get("state") == [state] and
                     (len(query.get("code", [])) == 1 or "error" in query))
            if valid:
                result.append(None if "error" in query else query["code"][0])
            self.send_response(200 if valid else 400)
            self.send_header("Cache-Control", "no-store")
            self.send_header("Referrer-Policy", "no-referrer")
            self.send_header("Content-Security-Policy", "default-src 'none'")
            self.send_header("Content-Type", "text/plain; charset=utf-8")
            self.end_headers()
            self.wfile.write(("请返回 ZLauncher 查看结果。Return to ZLauncher." if valid else "Invalid request").encode())

    with HTTPServer(("127.0.0.1", 0), Callback) as server:
        host = "localhost:" + str(server.server_port)
        redirect = "http://" + host
        url = AUTH + "authorize?" + urlencode(dict(client_id=CLIENT, scope=SCOPE, response_type="code",
            redirect_uri=redirect, state=state, code_challenge=challenge, code_challenge_method="S256",
            prompt="select_account"))
        if sys.platform == "win32":
            os.startfile(url)
        elif not webbrowser.open(url):
            raise LoginError("请检查默认浏览器 / Cannot open browser")
        until = time.monotonic() + 180
        server.timeout = 0.5
        while not result and time.monotonic() < until:
            server.handle_request()
        if not result or not result[0]:
            raise LoginError("登录取消或超时 / Cancelled or timed out")
        return dict(grant_type="authorization_code", code=result[0], code_verifier=verifier,
                    redirect_uri=redirect)


def request(stage, url, bearer=None, **kwargs):
    # No redirects, .netrc credentials, proxy overrides or response bodies in errors.
    with requests.Session() as session:
        session.trust_env = False
        headers = {"Accept": "application/json", "User-Agent": "ZLauncher/1.7.1"}
        if bearer:
            headers["Authorization"] = "Bearer " + bearer
        try:
            response = session.request("GET" if bearer else "POST", url, headers=headers,
                                       allow_redirects=False, timeout=(8, 20), **kwargs)
            if response.status_code == 200:
                return response.json()
        except (requests.RequestException, ValueError):
            raise LoginError(stage + " 网络异常 / Check connection") from None
        status = response.status_code
        if stage == "Microsoft" and status == 400:
            raise LoginError("微软授权失效或配置错误，请重新登录 / Microsoft authorization failed. Sign in again.")
        if stage == "Minecraft" and status == 403:
            raise LoginError("Minecraft 403 · 登录已返回，游戏服务拒绝访问，暂时无法验证游戏权益。请等待项目更新。 / Minecraft denied access. Ownership could not be verified. Check project updates.")
        if stage == "Profile" and status == 404:
            raise LoginError("未找到 Java 版档案 / Set up your Java profile")
        if stage == "XSTS":
            raise LoginError("请检查 Xbox 档案、地区及家庭权限 / Check Xbox profile and permissions")
        raise LoginError(f"{stage} HTTP {status} · 请重新登录 / Sign in again")


def authenticate(refresh=None):
    grant = dict(grant_type="refresh_token", refresh_token=refresh) if refresh else authorize()
    msa = request("Microsoft", AUTH+"token", data=dict(client_id=CLIENT, scope=SCOPE, **grant))
    xbox = request("Xbox", "https://user.auth.xboxlive.com/user/authenticate",
                   json=dict(Properties=dict(AuthMethod="RPS", SiteName="user.auth.xboxlive.com",
                             RpsTicket="d="+msa["access_token"]), RelyingParty="http://auth.xboxlive.com",
                             TokenType="JWT"))
    xsts = request("XSTS", "https://xsts.auth.xboxlive.com/xsts/authorize",
                   json=dict(Properties=dict(SandboxId="RETAIL", UserTokens=[xbox["Token"]]),
                             RelyingParty="rp://api.minecraftservices.com/", TokenType="JWT"))
    user = xsts["DisplayClaims"]["xui"][0]
    login = request("Minecraft", MC+"authentication/login_with_xbox",
                    json={"identityToken": "XBL3.0 x="+user["uhs"]+";"+xsts["Token"]})
    token = login["access_token"]
    if not re.fullmatch(r"[A-Za-z0-9._~+/=-]{20,16384}", token):
        raise LoginError("无效游戏凭据 / Invalid game credential")
    items = request("Ownership", MC+"entitlements/mcstore", token)["items"]
    if not any(i.get("name") in ("game_minecraft", "product_minecraft") for i in items):
        raise LoginError("未确认 Java 版所有权 / Java ownership not verified")
    profile = request("Profile", MC+"minecraft/profile", token)
    if not re.fullmatch(r"[A-Za-z0-9_]{1,16}", profile["name"]) or not re.fullmatch(r"[0-9a-fA-F]{32}", profile["id"]):
        raise LoginError("无效 Java 档案 / Invalid profile")
    # Older XSTS replies omit xid. Only use the Minecraft response for display/launch
    # metadata; the decoded claim is never used to decide ownership or access.
    xid = str(user.get("xid", ""))
    if not xid and token.count(".") == 2:
        try:
            claims = json.loads(base64.urlsafe_b64decode(token.split(".")[1]+"==="))
            xid = str(claims.get("xuid", ""))
        except (ValueError, AttributeError):
            pass
    return dict(refresh=msa.get("refresh_token") or refresh, game=dict(
        name=profile["name"], uuid=profile["id"], token=token, xuid=xid if re.fullmatch(r"[0-9]{1,20}", xid) else "",
        expires=int(time.time())+min(int(login["expires_in"]), 86400)))


def vault(op, value=None):
    if sys.platform == "darwin":
        from keyring.backends.macOS import Keyring
        store = Keyring()
        key = ("ZLauncher."+CLIENT, "Microsoft")
        if op == "read":
            return store.get_password(*key)
        if op == "write":
            store.set_password(*key, value)
        elif store.get_password(*key) is not None:
            store.delete_password(*key)
        return
    if sys.platform != "win32":
        raise LoginError("Unsupported credential store")
    import ctypes as c
    import tempfile

    class Blob(c.Structure):
        _fields_ = [("size", c.c_ulong), ("ptr", c.c_void_p)]

    path = Path(os.environ["LOCALAPPDATA"])/"ZLauncher"/"Microsoft.dpapi"
    if op == "delete":
        path.unlink(missing_ok=True)
        return
    writing = op == "write"
    if not writing and not path.exists():
        return None
    raw = value.encode() if writing else path.read_bytes()
    src = Blob(len(raw), c.cast(c.c_char_p(raw), c.c_void_p))
    dest = Blob()
    api = c.windll.crypt32
    fn = api.CryptProtectData if writing else api.CryptUnprotectData
    if not fn(c.byref(src), None, None, None, None, 1, c.byref(dest)):
        raise LoginError("Windows 加密存储不可用 / DPAPI unavailable")
    try:
        data = c.string_at(dest.ptr, dest.size)
    finally:
        c.memset(dest.ptr, 0, dest.size)
        c.windll.kernel32.LocalFree(c.c_void_p(dest.ptr))
    if not writing:
        return data.decode()
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as out:
        out.write(data)
    os.replace(out.name, path)


def execute(cmd, account=None):
    try:
        if cmd == "logout":
            vault("delete")
            return {}
        if cmd == "remember":
            if not account["refresh"]:
                raise LoginError("请重新登录 / Sign in again")
            vault("write", account["refresh"])
            return dict(account, saved=True)
        if cmd == "login":
            vault("delete")
            return authenticate()
        if cmd == "restore":
            token = vault("read")
            if not token:
                return {}
        elif cmd == "renew":
            token = account["refresh"]
            if not token:
                raise LoginError("请重新登录 / Sign in again")
        else:
            raise LoginError("Invalid action")
        updated = authenticate(token)
        if cmd == "renew" and updated["game"]["uuid"] != account["game"]["uuid"]:
            raise LoginError("账号已变化 / Sign in again")
        if cmd == "restore" or account.get("saved"):
            return execute("remember", updated)
        return updated
    except LoginError as error:
        return {"error": str(error)}
    except Exception:
        return {"error": "登录或安全存储失败 / Check login and secure storage"}


if __name__ == "__main__":
    # Parent process pipes only. Never print diagnostics containing request data.
    if not sys.stdout.isatty() and not sys.stdin.isatty():
        print(json.dumps(execute(sys.argv[1], json.loads(sys.stdin.readline().lstrip("\ufeff")))))
