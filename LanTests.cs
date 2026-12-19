using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
namespace QidongqiPortable {
class LanTests {
[STAThread] public static void Main(){
var j=new JavaScriptSerializer();
var r=j.Deserialize<LanRoom>(File.ReadAllText(Directory.GetFiles("lan-packs","*.json")[0]));
var path=Directory.GetFiles("cache/lan","*.zip")[0];
Console.WriteLine(j.Deserialize<LanRoom>(j.Serialize(r)).Code);
var result=GamePackageInstaller.Install(path,r.version,Path.GetFullPath("test-output"),null,CancellationToken.None);
Console.WriteLine(result.Root);
Console.WriteLine(Directory.GetFiles(Path.Combine(result.GameDirectory,"mods"),"*.jar").Length);
}}
}
