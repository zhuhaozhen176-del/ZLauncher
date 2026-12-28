using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal sealed partial class MainForm
    {
        public sealed class GameIdentity
        {
            public string name, uuid, token, xuid;
            public long expires;
        }
        public sealed class MicrosoftSession
        {
            public GameIdentity game;
            public string refresh, error;
            public bool saved;
        }
        private readonly Button accountButton = new RoundedButton();
        private MicrosoftSession account = new MicrosoftSession();
        private bool signingIn, checkedAccount;
        private string Player { get { return account.game == null ? "" : account.game.name; } }

        private MicrosoftSession Exchange(string action, MicrosoftSession previous)
        {
            var serializer = new JavaScriptSerializer();
            var info = new ProcessStartInfo(Path.Combine(home, "python", "python.exe"),
                QuoteCommandArg(Path.Combine(home, "ms_account.py")) + " " + action) {
                WorkingDirectory = home, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8 };
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
            using(var worker = Process.Start(info))
            {
                worker.BeginErrorReadLine();
                worker.StandardInput.WriteLine(serializer.Serialize(previous));
                worker.StandardInput.Close();
                var result = worker.StandardOutput.ReadToEnd();
                worker.WaitForExit();
                if(worker.ExitCode!=0 || result.Length==0) throw new IOException();
                return serializer.Deserialize<MicrosoftSession>(result);
            }
        }

        private async Task<bool> AccountAction(string action)
        {
            if(signingIn) return false;
            signingIn = true;
            PushState(true);
            bool en = Localization.IsEnglish;
            try {
                var next = await Task.Run(()=>Exchange(action, account));
                if(IsDisposed) return false;
                if(next.error != null) {
                    if(action=="logout") account=new MicrosoftSession();
                    MessageBox.Show(this,next.error + (action=="logout" ? "\n本机凭据可能未清除 / Saved login may remain" : ""), "ZLauncher");
                    return false;
                }
                account=next;
                if(action=="login" && account.game!=null &&
                    MessageBox.Show(this, en ? "Remember this account on this PC? Choose No on shared devices." :
                    "在此电脑上记住账号并自动登录？共享电脑请选择“否”。", "ZLauncher · " + Player,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)==DialogResult.Yes) {
                    var saved=await Task.Run(()=>Exchange("remember", next));
                    if(saved.error==null) account=saved;
                    else MessageBox.Show(this, saved.error);
                }
                return account.game!=null;
            } catch {
                if(!IsDisposed) MessageBox.Show(this,"账号操作失败，请重试 / Account operation failed. Please retry.");
                return false;
            } finally {
                signingIn=false;
                if(!IsDisposed) accountButton.Text=account.game==null ? "Microsoft 登录 / Sign in" : Player+" · 退出 / Sign out";
                if(!IsDisposed) PushState(true);
            }
        }

        private async Task<bool> EnsurePlayer()
        {
            if(signingIn) return false;
            if(account.game==null) return await AccountAction("login");
            if(account.game.expires <= (long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds+300)
                return await AccountAction("renew");
            return true;
        }
    }
}
