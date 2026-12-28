import base64
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch, Mock
from urllib.parse import urlsplit, parse_qs

import requests
import launcher
import ms_account as auth


class Accounts(unittest.TestCase):
    def test_real_callback(self):
        info = {}
        def browser(url):
            query = parse_qs(urlsplit(url).query)
            info.update(query)
            def visit():
                with requests.Session() as http:
                    http.trust_env = False
                    dest = query["redirect_uri"][0]
                    for state in ["invalid", query["state"][0]]:
                        res = http.get(dest, params=dict(code="test",state=state), timeout=5)
                        info[state] = res.status_code
            threading.Thread(target=visit,daemon=True).start()
            return True
        with patch.object(auth.webbrowser,"open",browser), patch.object(os,"startfile",browser,create=True):
            grant = auth.authorize()
        self.assertEqual(info["invalid"],400)
        self.assertEqual(grant["code"],"test")
        self.assertEqual(info["code_challenge_method"],["S256"])
        digest=hashlib.sha256(grant["code_verifier"].encode()).digest()
        self.assertEqual(info["code_challenge"][0],base64.urlsafe_b64encode(digest).decode().rstrip("="))

    def replies(self, owns=True):
        return [dict(refresh_token="rotated", access_token="msa"),dict(Token="xbox"),
                dict(DisplayClaims=dict(xui=[dict(uhs="hash",xid="42")]),Token="xsts"),
                dict(access_token="game"+"x"*50,expires_in=3600),
                dict(items=[dict(name="game_minecraft")] if owns else []),
                dict(name="My_Test",id="a"*32)]

    def test_refresh(self):
        with patch.object(auth,"vault",return_value="old") as vault, patch.object(auth,"request",side_effect=self.replies()):
            result=auth.execute("restore")
            self.assertEqual(result["game"]["name"],"My_Test")
            self.assertNotIn("refresh",result["game"])
            vault.assert_called_with("write","rotated")
            self.assertEqual(auth.execute("logout"),{})
            vault.assert_called_with("delete")

    def test_session_only(self):
        with patch.object(auth,"authorize",return_value={}),patch.object(auth,"vault") as vault,patch.object(auth,"request",side_effect=self.replies()):
            result=auth.execute("login")
            vault.assert_called_once_with("delete")
            self.assertNotIn("saved",result)
            self.assertTrue(auth.execute("remember", result)["saved"])

    def test_no_entitlement(self):
        with patch.object(auth,"request",side_effect=self.replies(False)):
            with self.assertRaises(auth.LoginError):
                auth.authenticate("temporary")

    def test_no_leaks(self):
        with patch.object(auth.requests.Session,"request",side_effect=requests.ConnectionError("secret")):
            with self.assertRaises(auth.LoginError) as ctx:
                auth.authenticate("dontprint")
            self.assertNotIn("secret",str(ctx.exception))
        for s in ["--accessToken secret","Bearer secret","refresh_token=secret","secret"]:
            self.assertNotIn("secret",launcher.safe_line(s,"secret"))
        with self.assertRaises(launcher.LaunchError):
            launcher.launch(Path("."),"version","Alex",4096)

    @unittest.skipUnless(sys.platform=="win32","DPAPI")
    def test_dpapi(self):
        with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,LOCALAPPDATA=d):
            auth.vault("write","fake-refresh")
            path=Path(d)/"ZLauncher/Microsoft.dpapi"
            self.assertNotIn(b"fake-refresh",path.read_bytes())
            self.assertEqual(auth.vault("read"),"fake-refresh")
            path.write_bytes(b"broken")
            self.assertIn("error",auth.execute("restore"))
            auth.vault("delete")
            self.assertFalse(path.exists())

    def test_java(self):
        with tempfile.TemporaryDirectory() as d:
            f=Path(d)/"Probe.java"
            f.write_text("""public class Probe {
            public static void main(String[] args) {
              if (!args[1].equals("fake-session") || System.getProperty("sun.java.command").contains(args[1]))
                throw new RuntimeException("session error");
              System.out.println("OK");
            }}""")
            subprocess.run(["javac",str(f)],check=True)
            cmd=launcher.protected_command(["java","-cp",d,"Probe","--accessToken","Z_AUTH_PIPE"],"Probe",{"xuid":""})
            self.assertNotIn("fake-session"," ".join(cmd))
            self.assertEqual(subprocess.check_output(cmd,input=b"fake-session\n").strip(),b"OK")


if __name__=="__main__":
    unittest.main()
