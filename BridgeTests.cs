using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
namespace QidongqiPortable {
internal sealed partial class MainForm {
[STAThread] public static void Main(){
Localization.Initialize(Environment.CurrentDirectory);
try {using(var f=new MainForm()){
f.RunBridge();}}catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}} public void RunBridge(){var f=this; var j=new JavaScriptSerializer();
var meta=Directory.GetFiles("lan-packs","*.json")[0];
var r=j.Deserialize<LanRoom>(File.ReadAllText(meta));
var nets=new[]{"127.0.0.1/255.0.0.0"};
r.path=Path.GetFullPath(Path.ChangeExtension(meta,"zip")); r.ticket=Guid.NewGuid().ToString("N");r.player="测试";r.port=50155;
var req=new{op="serve",room=r,nets=nets};
using(var p=f.LanProcess(req)){
try{
var line=p.StandardOutput.ReadLine();
Console.WriteLine(line);
if(line==null||!j.Deserialize<LanRoom>(line).ready) throw new Exception("publish failed");
using(var q=f.LanProcess(new {op="scan",nets=nets,target="127.0.0.1"})){
var reply=q.StandardOutput.ReadLine();
var room=j.Deserialize<LanRoom>(reply).rooms.Single();
if(room.player!=r.player || room.digest!=r.digest) throw new Exception("room mismatch");
Console.WriteLine("Bridge passed "+room.Code);
}
}finally{p.StandardInput.Close();if(!p.WaitForExit(4000))p.Kill();}
}
}
}}


