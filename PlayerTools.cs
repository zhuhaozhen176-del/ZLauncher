using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QidongqiPortable {
internal static class FirstRun {
    internal const string Revision = "1.0";
    internal static bool Accept(string home) {
        string path = Path.Combine(home, "agreement-v" + Revision + ".accepted");
        try {
            if (File.Exists(path) && File.ReadAllText(path) == Revision) return true;
            if (!ShowAgreement(home, null)) return false;
            File.WriteAllText(path, Revision);
            return true;
        } catch(Exception ex) { MessageBox.Show(ex.Message,"ZLauncher"); return false; }
    }

    internal static bool ShowAgreement(string home, Form owner) {
        bool en = Localization.IsEnglish, initial = owner == null;
        string filename = en ? "Agreement.en.txt" : "Agreement.zh-CN.txt";
        string body;
        try {
            body = File.ReadAllText(Path.Combine(home, filename), Encoding.UTF8);
            if (String.IsNullOrWhiteSpace(body)) throw new InvalidDataException(filename);
        } catch (Exception) {
            MessageBox.Show(en ? "Cannot load the user agreement. Reinstall ZLauncher." : "无法读取用户协议，请重新安装启动器。", "ZLauncher");
            return false;
        }
        using(var form = new Form {Text=en?"ZLauncher · User agreement":"ZLauncher · 用户协议",
                ClientSize=new Size(680,520),MinimumSize=new Size(510,400),BackColor=Color.White,
                StartPosition=initial?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
                Font=SystemFonts.MessageBoxFont,MinimizeBox=false,MaximizeBox=false}) {
            var stretch = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            var bottom = AnchorStyles.Right | AnchorStyles.Bottom;
            form.Controls.Add(new Label {Text=(en?"User agreement and privacy notice":"用户协议与隐私说明")+"  ·  v"+Revision,
                Font=new Font(form.Font.FontFamily,14,FontStyle.Bold),Bounds=new Rectangle(22,18,635,34),Anchor=stretch});
            form.Controls.Add(new Label {Name="notice",BackColor=Color.FromArgb(240,246,255),
                ForeColor=Color.FromArgb(22,75,133),Padding=new Padding(9,5,9,4),Bounds=new Rectangle(24,58,632,78),Anchor=stretch,
                Text=en?"Preview status · Windows sign-in returned HTTP 403 from Minecraft. Until ownership can be verified, single-player and LAN play are unavailable. Mac sign-in is unverified. Keep your existing installation."
                       :"测试公告  ·  Windows 实测中，微软登录已返回，Minecraft 接口返回 HTTP 403。无法确认游戏权益时，单人和局域网游戏均无法启动。Mac 登录尚未实机验证，请保留原安装。"});
            form.Controls.Add(new TextBox {Name="agreement",Text=body.Replace("\r\n","\n").Replace("\n","\r\n"),
                Multiline=true,ReadOnly=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,
                BackColor=Color.White,ForeColor=Color.FromArgb(27,41,60),Font=new Font("Microsoft YaHei UI",10),
                Bounds=new Rectangle(24,150,632,300),Anchor=stretch|AnchorStyles.Bottom,TabStop=true});
            var close=new Button {Text=initial?(en?"Decline and exit":"拒绝并退出"):(en?"Close":"关闭"),
                DialogResult=DialogResult.Cancel,Bounds=new Rectangle(initial?330:498,466,158,36),Anchor=bottom};
            form.Controls.Add(close);
            form.CancelButton=close;
            form.ActiveControl=close;
            if(initial) form.Controls.Add(new Button {Text=en?"Agree and continue":"同意并继续",
                DialogResult=DialogResult.OK,Bounds=new Rectangle(498,466,158,36),Anchor=bottom,
                BackColor=Color.FromArgb(19,105,199),ForeColor=Color.White,FlatStyle=FlatStyle.Flat});
            return (initial ? form.ShowDialog() : form.ShowDialog(owner))==DialogResult.OK;
        }
    }
}

internal sealed partial class MainForm {
    bool worldBusy, bgRunning;
    volatile bool bgCancel;
    volatile Process bgProcess;
    void ToolEvent(string name,object data) {
        if(IsDisposed || !webReady || web==null || web.CoreWebView2==null) return;
        var ignored=web.CoreWebView2.ExecuteScriptAsync("window."+name+"("+json.Serialize(data)+")");
    }
    async Task WorldAction(Dictionary<string,object> m) {
        var game=GameDirectory();
        var op=ArgString(m,"op");
        string name=ArgString(m,"name"),selected=ArgString(m,"selected");
        if(worldBusy || game==null || installingGamePackage || (op!="list" && activeLaunches.Count>0)) {
            ToolEvent("worldResult",new {error=game==null?"请选择游戏实例 / Select an instance":"请先关闭游戏并等待操作完成 / Close the game and wait for other tasks"}); return;
        }
        if(op!="list" && ArgString(m,"game")!=Path.GetFullPath(game).TrimEnd('\\')) {
            ToolEvent("worldResult",new {error="实例已更改，请刷新 / Refresh the instance"});return;
        }
        if(op=="restore" && MessageBox.Show(this,(Localization.IsEnglish?"Restore this backup? The current world will be backed up first.":"恢复此备份？将先备份当前世界。")+"\n"+name+"\n"+selected,
            "ZLauncher",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) op="list";
        worldBusy=true;
        try {
            string request=json.Serialize(new {game,op,name,selected});
            var result=await Task.Run(()=>{
                var info=new ProcessStartInfo(Path.Combine(home,"python","python.exe"),"-B world_saves.py"){
                    WorkingDirectory=home,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
                info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
                using(var p=Process.Start(info)) {
                    var err=p.StandardError.ReadToEndAsync();
                    byte[] bytes=Encoding.UTF8.GetBytes(request);
                    p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.Close();
                    var data=p.StandardOutput.ReadToEnd();p.WaitForExit();
                    if(p.ExitCode!=0 || data.Length==0) throw new IOException(err.Result);
                    return data;
                }
            });
            ToolEvent("worldResult",json.DeserializeObject(result));
        } catch(Exception ex){ToolEvent("worldResult",new {error=ex.Message});}
        finally {worldBusy=false;}
    }

    async Task BackgroundGame(string id) {
        if(bgRunning || installingGamePackage || !officialVersions.Any(v=>v.id==id) || localVersionIds.Contains(id)) {
            ToolEvent("downloadEvent",new {id,state="error",detail="请检查版本是否已存在或稍后重试 / Check local versions or retry later"});return;
        }
        bgRunning=true;bgCancel=false;
        try {
            var timer=Stopwatch.StartNew();
            string library=GameLibraryDirectory;
            string raw=await Task.Run(()=>RunOfficialHelperCore(true,line=>{
                if(timer.ElapsedMilliseconds<250) return;
                timer.Restart();
                BeginInvoke((Action)(()=>{if(bgRunning) ReportDownload(id,line);}));
            },"download",id,library));
            var file=json.Deserialize<OfficialDownloadResult>(raw);
            var inspection=await Task.Run(()=>GamePackageInstaller.Inspect(file.path));
            if(!inspection.IsValid) throw new InvalidDataException(inspection.Error);
            localVersionIds.Add(id);
            RefreshOfficialRows();
            // Register just this archive. Keep the player's current package and loader selections.
            if(!packageList.Items.Cast<ListViewItem>().Any(x=>x.Tag is GamePackageInfo &&
               String.Equals(((GamePackageInfo)x.Tag).ArchivePath,file.path,StringComparison.OrdinalIgnoreCase))) {
                var row=new ListViewItem(new[]{Path.GetFileName(file.path),String.Join(", ",inspection.Versions.ToArray()),
                    Localization.T("可创建实例"),(new FileInfo(file.path).Length/1048576d).ToString("F1")+" MB"});
                row.Tag=inspection;
                row.ToolTipText=file.path;
                packageList.Items.Add(row);
                packageEmptyState.Visible=false;
            }
            ToolEvent("downloadEvent",new {id,state="success",percent=100,detail=Path.GetFileName(file.path)});
        } catch(Exception ex) {
            ToolEvent("downloadEvent",new {id,state=bgCancel?"cancelled":"error",detail=bgCancel?"":ex.Message});
        } finally {bgProcess=null;bgRunning=false;}
    }
    void ReportDownload(string id,string line) {
        var match=Regex.Match(line,@"(\d+)\s*/\s*(\d+)\s*$");
        int done,total;int? percent=null;
        if(match.Success && Int32.TryParse(match.Groups[1].Value,out done) && Int32.TryParse(match.Groups[2].Value,out total) && total>0)
            percent=(int)Math.Min(99,100L*done/total);
        ToolEvent("downloadEvent",new {id,state="running",detail=line,percent});
    }
}
}
