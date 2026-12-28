using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace QidongqiPortable {
internal sealed partial class MainForm {
 [STAThread] public static void Main() {
    if(!File.Exists("account-test-only"))throw new Exception("Use isolated test directory");
    Environment.SetEnvironmentVariable("LOCALAPPDATA", Environment.CurrentDirectory);
    Localization.Initialize(Environment.CurrentDirectory);
    Application.EnableVisualStyles();
    var f=new MainForm{Opacity=0,ShowInTaskbar=false};
    f.Shown+=async delegate {
        try {await f.TestAccount();}
        catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
        finally {f.Close();}
    };
    Application.Run(f);
 }
 async Task TestAccount(){
    for(int i=0;i<100&&(!webReady||!checkedAccount||signingIn);i++)await Task.Delay(100);
    if(!webReady||!checkedAccount||signingIn||Player!="")throw new Exception("WebView or restore failure "+webReady+" "+checkedAccount+" "+signingIn+" "+ (webReady?await web.ExecuteScriptAsync("document.getElementById('accountBtn').innerText"):""));
    Console.WriteLine("PASS startup restore");
    foreach(bool en in new[]{false,true}){
        Localization.SetEnglish(en);
        PushState(true);
        await Task.Delay(180);
        bool seen=false;
        using(var timer=new Timer{Interval=70}){
            timer.Tick+=delegate{
                foreach(Form dialog in Application.OpenForms){
                    var controls=dialog.Controls.Find("agreement",true);
                    if(controls.Length==0)continue;
                    seen=controls[0].Text.Contains(en?"Contact and feedback":"联系与反馈")
                      && controls[0].Text.Contains("1360292774@qq.com")
                      && dialog.CancelButton!=null && dialog.Controls.Count==4;
                    dialog.Close();
                    return;
                }
            };
            timer.Start();
            await web.ExecuteScriptAsync("document.getElementById('agreementBtn').click()");
            for(int i=0;i<30&&!seen;i++)await Task.Delay(60);
            if(!seen || File.Exists("agreement-v1.0.accepted"))throw new Exception("Settings agreement failed "+en);
        }
    }
    Console.WriteLine("PASS read-only agreement in Chinese and English");
    var fixture=new MicrosoftSession {refresh="TEST_SECRET",game=new GameIdentity {name="Fake_User",token="TEST_SECRET"}};
    if (!Exchange("remember",fixture).saved) throw new Exception("Secure store failure");
    account=fixture;
    PushState(true);
    await Task.Delay(250);
    var result=await web.ExecuteScriptAsync("document.getElementById('playerId').textContent");
    if(result!="\"Fake_User\""||json.Serialize(BuildState()).Contains("TEST_SECRET"))throw new Exception("Unexpected public state "+result);
    await web.ExecuteScriptAsync("document.getElementById('accountBtn').click()");
    for(int i=0;i<50&&(Player!=""||signingIn);i++)await Task.Delay(100);
    if(Player!=""||signingIn)throw new Exception("Logout failed");
    if(File.Exists(Path.Combine(Environment.CurrentDirectory,"ZLauncher","Microsoft.dpapi")))throw new Exception("Vault not cleared");
    Console.WriteLine("PASS signed-in UI, secret isolation and logout");
    File.WriteAllText("test.log","game start\n--accessToken TEST_SECRET\n");
    CrashLogExporter.Export("result.zip","test.log",Environment.CurrentDirectory,"test",DateTime.UtcNow,1);
    using(var zip=ZipFile.OpenRead("result.zip"))
    using(var reader=new StreamReader(zip.GetEntry("launcher-session.log").Open())){
        var data=reader.ReadToEnd();
        if(data.Contains("TEST_SECRET")||!data.Contains("game start"))throw new Exception("Export failed");
    }
    Console.WriteLine("PASS diagnostic export");
 }
}
}
