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
    internal static bool Accept(string home) {
        string path=Path.Combine(home,"agreement-preview-v2.accepted");
        try {
            if(File.Exists(path) && File.ReadAllText(path)=="preview-v2") return true;
            bool en=Localization.IsEnglish;
            using(var form=new Form {Text=en?"ZLauncher 1.7.0 · Preview notice":"ZLauncher 1.7.0 · 测试版使用告知",ClientSize=new Size(500,320),
                BackColor=Color.White,StartPosition=FormStartPosition.CenterScreen,Font=SystemFonts.MessageBoxFont,
                FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}) {
                var yes=new Button {Text=en?"Agree":"同意",DialogResult=DialogResult.OK,Bounds=new Rectangle(346,261,130,36),
                    BackColor=Color.FromArgb(19,105,199),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
                var no=new Button {Text=en?"Decline":"拒绝",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(206,261,130,36)};
                form.Controls.Add(new Label {Text=form.Text,Font=new Font(form.Font.FontFamily,15,FontStyle.Bold),Bounds=new Rectangle(22,18,450,34)});
                var notice=en
                    ? "Microsoft sign-in returned to ZLauncher, but Minecraft denied access (HTTP 403). Until access works, this preview cannot verify ownership or start single-player or LAN games. Keep your current installation.\r\n\r\nSign in only on Microsoft’s site in your browser. If you choose Remember, Windows encrypts a refresh token for your Windows account. Sign out to clear it. Browser sessions remain active.\r\n\r\nUse trusted mods only. Check logs and LAN packs for private data before sharing. Decline exits and asks again next time."
                    : "本次实测中，微软登录已返回启动器，但 Minecraft 拒绝了访问（HTTP 403）。验证恢复前，本测试版无法确认游戏权益，也无法启动单人或局域网游戏。请保留现有版本。\r\n\r\n只在浏览器的微软官网输入密码。选择记住后，Windows 会为当前用户加密保存刷新令牌。退出登录可清除本机凭据，浏览器仍可能保持登录。\r\n\r\n请仅使用可信模组。分享日志或联机包前请检查隐私信息。拒绝将退出，下次启动时会再次询问。";
                form.Controls.Add(new TextBox {Name="notice",Text=notice,ReadOnly=true,Multiline=true,WordWrap=true,
                    ScrollBars=ScrollBars.Vertical,BackColor=Color.White,Bounds=new Rectangle(24,62,452,178)});
                form.Controls.Add(no);form.Controls.Add(yes);form.CancelButton=no;
                if(form.ShowDialog()!=DialogResult.OK) return false;
                File.WriteAllText(path,"preview-v2");
                return true;
            }
        } catch(Exception ex) { MessageBox.Show(ex.Message,"ZLauncher"); return false; }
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
