using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace QidongqiPortable
{
    internal sealed partial class MainForm
    {
        bool updatingLauncher, applyingUpdate;
        void UpdateEvent(string data)
        {
            if(IsDisposed || web==null || web.CoreWebView2==null) return;
            var ev=json.Deserialize<Dictionary<string,object>>(data);
            if(ArgString(ev,"state")=="exit"){ Close(); return; }
            var ignored=web.CoreWebView2.ExecuteScriptAsync("window.__update("+json.Serialize(ev)+")");
        }

        async Task UpdateCommand(Dictionary<string,object> m)
        {
            string op=ArgString(m,"op");
            if(op=="history"){Process.Start("https://github.com/zhuhaozhen176-del/ZLauncher/releases");return;}
            if(op=="cancel"){
                if(updatingLauncher && !applyingUpdate) File.WriteAllText(Path.Combine(home,".updates","cancel"),"");
                return;
            }
            if(updatingLauncher){UpdateEvent("{\"state\":\"busy\"}");return;}
            if(op=="install" && (activeLaunches.Count>0 || installingGamePackage || bgRunning || worldBusy || !Enabled)){
                UpdateEvent("{\"state\":\"defer\"}");return;
            }
            var info=new ProcessStartInfo(Path.Combine(home,"python","python.exe"),
                QuoteCommandArg(Path.Combine(home,"updater.py"))+" "+QuoteCommandArg(Application.ExecutablePath))
            {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=home,
             RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
            info.EnvironmentVariables.Remove("ZLAUNCHER_CURSEFORGE_API_KEY");
            applyingUpdate=op=="install";
            updatingLauncher=true;
            string final=null;
            try {
                if(op=="download" || op=="start"){
                    var flag=Path.Combine(home,".updates","cancel");
                    if(File.Exists(flag)) File.Delete(flag);
                }
                using(var proc=Process.Start(info)){
                    proc.StandardInput.WriteLine(json.Serialize(m));
                    proc.StandardInput.Close();
                    string line;
                    while((line=await proc.StandardOutput.ReadLineAsync())!=null){
                        if(!line.StartsWith("UPDATE "))continue;
                        var data=line.Substring(7);
                        var kind=ArgString(json.Deserialize<Dictionary<string,object>>(data),"state");
                        if(kind=="progress" || (kind=="prefs" && op=="start")) UpdateEvent(data);
                        else final=data;
                    }
                }
            } catch(Exception){final=null;}
            finally{ updatingLauncher=false; applyingUpdate=false; }
            if(final==null || (op=="start" && final.Contains("\"error\"")))
                final=op=="start" ? "{\"state\":\"idle\"}" : "{\"state\":\"error\"}";
            UpdateEvent(final);
        }
    }
}
