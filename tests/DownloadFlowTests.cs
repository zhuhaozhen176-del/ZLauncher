using System;
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace QidongqiPortable {
internal sealed partial class MainForm {
[STAThread] public static void Main() {
 if(!File.Exists("download-test-only"))throw new Exception("Use an isolated test directory");
 Localization.Initialize(Environment.CurrentDirectory);
 Application.EnableVisualStyles();
 foreach(var agree in new[]{false,true}){
   using(var timer=new Timer{Interval=60}){
     timer.Tick+=delegate{
       foreach(Form dialog in Application.OpenForms)if(dialog.Text=="ZLauncher · 用户协议"){
         timer.Stop();
         if(!Array.Exists(dialog.Controls.Find("notice",true), c=>c.Text.Contains("403"))) throw new Exception("Missing login notice");
         if(!Array.Exists(dialog.Controls.Find("agreement",true), c=>c.Text.Contains("MPL-2.0") && c.Text.Contains("隐私")))throw new Exception("Missing agreement");
         foreach(Control control in dialog.Controls)if(control.Text==(agree?"同意并继续":"拒绝并退出")){
           ((Button)control).PerformClick();return;
         }
       }
     };
     timer.Start();
     if(FirstRun.Accept(Environment.CurrentDirectory)!=agree)throw new Exception("Consent state");
     if(File.Exists("agreement-v1.0.accepted")!=agree)throw new Exception("Consent persistence");
   }
 }
 if(!FirstRun.Accept(Environment.CurrentDirectory))throw new Exception("Consent missing");
 Console.WriteLine("PASS agreement decline, accept and persistence");
 var f=new MainForm{Opacity=0,ShowInTaskbar=false};
 f.Shown+=async delegate {try{await f.TestDownload();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}finally{f.Close();}};
 Application.Run(f);
}
async Task TestDownload(){
 for(int i=0;i<100&&!webReady;i++) await Task.Delay(100);
 if(!webReady) throw new Exception("WebView2 not ready");
 await web.ExecuteScriptAsync("document.getElementById('newGameBtn').click()");
 await Task.Delay(300);
 officialVersions.Clear();
 officialVersions.Add(new OfficialVersion{id="1.20.1",type="release",releaseTime="2023"});
 RefreshOfficialRows(); PushState(true);
 await Task.Delay(300);
 Console.WriteLine(await web.ExecuteScriptAsync("document.querySelector('#offRows tr').click();document.querySelector('#offRows').innerText"));
 await Task.Delay(500);
 Console.WriteLine("handle="+officialList.IsHandleCreated+" selected="+officialList.SelectedItems.Count+" enabled="+officialDownloadButton.Enabled+" row="+officialList.Items[0].Selected);
 Console.WriteLine(await web.ExecuteScriptAsync("[document.getElementById('offDownloadBtn').disabled,document.getElementById('offStatus').innerText,document.querySelector('#offRows tr').className]"));
 if (!officialDownloadButton.Enabled) throw new Exception("Download disabled");
 var confirmed=await web.ExecuteScriptAsync("document.querySelector('#offDownloadBtn').click();!document.querySelector('#taskShade').hidden && document.querySelector('#taskTitle').textContent.includes('1.20.1')");
 if(confirmed!="true")throw new Exception("No confirmation");
 await web.ExecuteScriptAsync("document.querySelector('#downloadBack').click()");
 await Task.Delay(100);
 if(installingGamePackage)throw new Exception("Downloaded without consent");
 bool sawProgress=false,finished=false;
 var timer=new System.Windows.Forms.Timer{Interval=70};
 timer.Tick+=delegate {
   foreach(Form dialog in Application.OpenForms){
    var op=dialog as OperationProgressForm;
    if(op==null)continue;
    op.Opacity=0;
    sawProgress=op.Modal;
    foreach(Control child in op.Controls){
     var bar=child as ProgressBar;
     if(bar!=null && bar.Value==100)finished=true;
    }
    if(finished||op.Failure!=null){
     Console.WriteLine("Modal="+sawProgress+" complete="+finished+" error="+op.Failure);
     timer.Stop(); op.DialogResult=DialogResult.No;op.Close();return;
    }
   }
 };
 timer.Start();
 await web.ExecuteScriptAsync("document.querySelector('#offDownloadBtn').click();document.querySelector('#downloadConfirm').click()");
 for(int i=0;i<70&&!finished;i++)await Task.Delay(100);
 timer.Stop();
 if(!finished||!sawProgress)throw new Exception("Flow failed");
 await Task.Delay(500);
 File.Delete(Path.Combine(GameLibraryDirectory,"sample-1.20.1.zip"));
 await RefreshGamePackages();
 await web.ExecuteScriptAsync("document.getElementById('newGameBtn').click()");
 await Task.Delay(300);
 await web.ExecuteScriptAsync("document.querySelector('#offRows tr').click()");
 await Task.Delay(300);
 await web.ExecuteScriptAsync("document.getElementById('offDownloadBtn').click();document.getElementById('downloadBg').click()");
 await Task.Delay(200);
 if(!bgRunning || !Enabled)throw new Exception("Background task not running");
 await web.ExecuteScriptAsync("document.querySelector('[data-page=launch]').click()");
 for(int i=0;i<80&&bgRunning;i++)await Task.Delay(100);
 var status=await web.ExecuteScriptAsync("document.getElementById('dlRows').textContent");
 Console.WriteLine("Background "+status);
 if(!localVersionIds.Contains("1.20.1")||!status.Contains("已完成"))throw new Exception("Background failed");
 var game=Path.Combine(home,"game");
 Directory.CreateDirectory(Path.Combine(game,"versions","1.20.1"));
 File.WriteAllText(Path.Combine(game,"versions","1.20.1","1.20.1.json"),"{}");
 Directory.CreateDirectory(Path.Combine(game,"saves","测试世界"));
 File.WriteAllText(Path.Combine(game,"saves","测试世界","level.dat"),"demo");
 rootBox.Text=game;ScanVersions();PushState(true);
 await web.ExecuteScriptAsync("document.querySelector('[data-page=worlds]').click()");
 await Task.Delay(800);
 Console.WriteLine(await web.ExecuteScriptAsync("document.getElementById('page-worlds').innerText"));
 await web.ExecuteScriptAsync("document.querySelector('#worldRows button').click()");
 await Task.Delay(900);
 if(await web.ExecuteScriptAsync("!!document.querySelector('#worldRows option')")!="true")throw new Exception("Snapshot missing");
 Console.WriteLine("PASS world page and backup");
}
}
}
