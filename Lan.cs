using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using MessageBox = QidongqiPortable.LocalizedMessageBox;

namespace QidongqiPortable {
internal sealed class LanRoom {
    public string player, ip, version, mc, digest, modhash, ticket, path, status, error;
    public long length;
    public int count, port, percent;
    public bool match, ready, cached, helper;
    public LanRoom[] rooms;
    public string Code { get { return digest == null ? "" : digest.Substring(0,10).ToUpperInvariant(); } }
}
internal sealed partial class MainForm {
    Process lanServer;
    LaunchMonitorForm lanMonitor;
    LanRoom hostRoom;
    Label lanState;
    string lanMessage = "在启动页选择实例后创建房间。进入单人世界，按 Esc → 对局域网开放。";
    static string[] Networks() {
        return NetworkInterface.GetAllNetworkInterfaces().Where(i=>i.OperationalStatus==OperationalStatus.Up &&
            i.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
            .SelectMany(i=>i.GetIPProperties().UnicastAddresses)
            .Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork && a.IPv4Mask!=null &&
                Regex.IsMatch(a.Address.ToString(),@"^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|169\.254\.)"))
            .Select(a=>a.Address+"/"+a.IPv4Mask).ToArray();
    }
    void StateLan(string text) {
        lanMessage=text;
        if(lanState!=null && !lanState.IsDisposed) lanState.Text=text;
    }
    Process LanProcess(object request) {
        var si=new ProcessStartInfo(Path.Combine(home,"python","python.exe"),"-B lan.py"){
            WorkingDirectory=home,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        si.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
        var p=Process.Start(si);
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(request)+"\n");
        p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
        p.StandardInput.BaseStream.Flush();
        return p;
    }
    async Task<LanRoom> LanCall(object req,CancellationToken token,OperationProgressForm progress=null) {
        using(var p=LanProcess(req))
        using(token.Register(delegate { try {p.Kill();} catch {} })) {
            var stderr=p.StandardError.ReadToEndAsync();
            string line;
            LanRoom result=null;
            while((line=await p.StandardOutput.ReadLineAsync())!=null) {
                var row=new JavaScriptSerializer().Deserialize<LanRoom>(line);
                if(row.status!=null) { if(progress!=null) progress.Report(row.status,row.percent); }
                else result=row;
            }
            var err=await stderr;
            token.ThrowIfCancellationRequested();
            if(result==null || result.error!=null) throw new IOException(result==null?"联机组件未返回结果 "+err:result.error);
            return result;
        }
    }
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr buffer,ref int size,bool order,int family,int kind,int reserved);
    internal static bool GameOwnsPort(int pid,int port) {
        if(pid<=0 || port<1024 || port>65535 || port==38461) return false;
        foreach(int family in new[]{2,23}) {
            int size=0;
            GetExtendedTcpTable(IntPtr.Zero,ref size,false,family,3,0);
            if(size<4) continue;
            var buf=Marshal.AllocHGlobal(size);
            try {
                if(GetExtendedTcpTable(buf,ref size,false,family,3,0)!=0) continue;
                // MIB_TCP[6]ROW_OWNER_PID: port bytes are in network order.
                int stride=family==2?24:56, offset=family==2?8:20;
                int count=Marshal.ReadInt32(buf);
                for(int i=0;i<count && 4+(i+1)*stride<=size;i++) {
                    int start=4+i*stride;
                    if(Marshal.ReadInt32(buf,start+stride-4)!=pid) continue;
                    int p=start+offset;
                    if(Marshal.ReadByte(buf,p)*256+Marshal.ReadByte(buf,p+1)!=port) continue;
                    if(family==2 && Marshal.ReadByte(buf,start+4)==127) continue;
                    if(family==23 && Enumerable.Range(0,15).All(j=>Marshal.ReadByte(buf,start+j)==0) && Marshal.ReadByte(buf,start+15)==1) continue;
                    return true;
                }
            } finally {Marshal.FreeHGlobal(buf);}
        }
        return false;
    }
    LaunchMonitorForm RunningLanGame(int port=0) {
        var game=GameDirectory();
        return activeLaunches.LastOrDefault(m=>m.LanGame!=null && m.LanVersion==SelectedVersion &&
            String.Equals(m.LanGame,game,StringComparison.OrdinalIgnoreCase) &&
            (port==0 || GameOwnsPort(m.GamePid,port)));
    }
    void ShowLan() {
        if(installingGamePackage) return;
        using(var f=new Form {Text="局域网联机",Font=Font,BackColor=Canvas,ClientSize=new Size(800,563),
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}) {
            var current=Label("当前实例  "+(selectedProfile==null?SelectedVersion:selectedProfile.name)+"   "+SelectedVersion,24,20,476);
            current.Font=navigationBold; current.AutoEllipsis=true;
            var host=Button("创建房间",515,14,126); StylePrimary(host);
            var stop=Button("停止共享",650,14,126);
            lanState=Label(lanMessage,24,60,750); lanState.Height=46; lanState.ForeColor=Accent;
            var note=Label("开放后同一子网可下载游戏、模组和配置，请只在可信网络共享。停止共享后仍需退出世界来结束联机。",24,109,750);
            var search=Button("搜索房间",650,145,126);
            var ip=new TextBox {Location=new Point(391,150),Width=248};
            var title=Label("附近的房间      可选填房主 IPv4 地址 →",24,151,360); title.Font=navigationBold;
            var list=new ListView {Location=new Point(24,190),Size=new Size(752,206),View=View.Details,
                FullRowSelect=true,MultiSelect=false,HideSelection=false};
            foreach(var col in new[]{"房主","Minecraft","模组","联机包","校验码","地址"}) list.Columns.Add(col);
            int[] widths={126,106,65,100,130,200};
            for(int i=0;i<6;i++) list.Columns[i].Width=widths[i];
            var hint=Label("正在搜索…",24,405,745); hint.ForeColor=Accent;
            var trust=Label("请与房主核对校验码。加入将安装并运行对方提供的游戏和模组。",24,450,568); trust.Height=55;
            var join=Button("信任并加入",607,443,168); StylePrimary(join); join.Height=45;
            join.Enabled=false;
            list.SelectedIndexChanged+=delegate {join.Enabled=list.SelectedItems.Count==1;};
            var helper=new CheckBox {Text="Fabric 房主临时加载 OfflineLAN（需 Fabric API，首次从 Modrinth 下载）",Location=new Point(24,501),Size=new Size(740,28)};
            var running=RunningLanGame();
            helper.Enabled=lanMonitor==null && running==null;
            if(running!=null && lanMonitor==null)
                lanState.Text="游戏正在运行。请在世界中对局域网开放，然后填写游戏显示的端口。";
            var manual=Button("填写游戏端口",607,64,168);
            manual.Visible=lanMonitor!=null && lanServer==null;
            if(manual.Visible) lanState.Width=562;
            EventHandler openPort=delegate {
                if(hostRoom==null && running==null) return;
                using(var d=new Form {Text="输入游戏中显示的局域网端口",ClientSize=new Size(370,116),StartPosition=FormStartPosition.CenterParent,Font=Font}) {
                    var input=new NumericUpDown{Minimum=1024,Maximum=65535,Value=25565,Location=new Point(24,29),Width=150};
                    var ok=Button("发布房间",203,24,140);ok.DialogResult=DialogResult.OK;
                    d.Controls.AddRange(new Control[]{input,ok});
                    if(d.ShowDialog(f)!=DialogResult.OK) return;
                    int port=(int)input.Value;
                    var live=lanMonitor??RunningLanGame(port);
                    if(live==null || !GameOwnsPort(live.GamePid,port)) {
                        MessageBox.Show(f,"当前游戏未开放这个端口。请在单人世界对局域网开放，填写聊天栏中的端口。");return;
                    }
                    if(hostRoom!=null) {PublishLan(hostRoom,port);return;}
                    if(MessageBox.Show(f,"同一子网的设备可以下载此实例的游戏、模组和配置。确认共享？","发布房间",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
                    f.Close();
                    PrepareLan(true,false,live,port);
                }
            };
            manual.Click+=openPort;
            f.Controls.AddRange(new Control[]{helper,manual,current,host,stop,lanState,note,search,ip,title,list,hint,trust,join});
            host.Enabled=lanMonitor==null && GameDirectory()!=null;
            stop.Enabled=lanMonitor!=null;
            stop.Click+=delegate {StopLan();f.Close();};
            if(running!=null) host.Text="填写端口开房";
            host.Click+=delegate {
                if(running!=null) {openPort(host,EventArgs.Empty);return;}
                bool opt=helper.Checked; f.Close();PrepareLan(true,opt);
            };
            using(var cancel=new CancellationTokenSource()) {
                search.Click+=async delegate {
                    search.Enabled=false; list.Items.Clear(); join.Enabled=false; hint.Text="正在搜索…";
                    try {
                        var res=await LanCall(new {op="scan",nets=Networks(),target=ip.Text.Trim()},cancel.Token);
                        if(f.IsDisposed) return;
                        foreach(var r in res.rooms) list.Items.Add(new ListViewItem(new[]{r.player,r.mc,r.count.ToString(),
                            (r.length/1048576.0).ToString("F0")+" MB",r.Code,r.ip+":"+r.port}){Tag=r});
                        hint.Text=list.Items.Count==0?"未发现房间。请检查同一 Wi-Fi、网络隔离和防火墙，或填入房主 IP 后搜索。":"选择房间后加入。相同联机实例会优先复用。";
                    } catch(Exception ex) {if(!f.IsDisposed) hint.Text=ex.Message;}
                    finally {if(!f.IsDisposed) search.Enabled=true;}
                };
                f.Shown+=delegate {search.PerformClick();};
                f.FormClosed+=delegate {cancel.Cancel();};
                join.Click+=delegate {
                    if(list.SelectedItems.Count!=1) return;
                    var r=(LanRoom)list.SelectedItems[0].Tag;
                    f.Close();JoinLan(r);
                };
                f.ShowDialog(this);
            }
        }
    }
    void PrepareLan(bool host,bool helper=false,LaunchMonitorForm live=null,int port=0) {
        var game=GameDirectory();
        if(game==null || installingGamePackage || lanMonitor!=null) {MessageBox.Show(this,"请先选择有效实例并结束已有共享。");return;}
        if(host && Networks().Length==0){MessageBox.Show(this,"请先连接局域网。");return;}
        if(host && live==null && !IsValidPlayerId(nameBox.Text) && !PromptForPlayerName()) return;
        LanRoom room=null;
        using(var progress=new OperationProgressForm("导出联机整合包","","","",CancelCurrentOperation)) {
            progress.Run(this,async delegate {
                BeginOperation(false);
                try {
                    room=await LanCall(new {op="prepare",helper=helper,root=GameRoot,game=game,version=SelectedVersion},operationToken.Token,progress);
                    var info=await Task.Run(()=>GamePackageInstaller.Inspect(room.path));
                    operationToken.Token.ThrowIfCancellationRequested();
                    if(!info.IsValid) throw new InvalidDataException(info.Error);
                } finally {EndOperation();}
            });
            if(progress.Failure!=null || progress.WasCancelled || room==null) return;
        }
        if(!host) {Process.Start("explorer.exe","/select,\""+room.path+"\"");return;}
        room.player=nameBox.Text; room.ticket=Guid.NewGuid().ToString("N");
        if(live!=null) {
            if(!activeLaunches.Contains(live) || !GameOwnsPort(live.GamePid,port)) {
                MessageBox.Show(this,"游戏端口已关闭，请重新对局域网开放。"); return;
            }
            room.player=live.LanPlayer;
            AttachLan(live,room);
            PublishLan(room,port);
            return;
        }
        StartGame(null,room);
    }


    void StopLan() {
        lanMonitor=null; hostRoom=null;
        CloseServer();
        StateLan("已停止分发联机包。要结束游戏联机，请房主退出当前世界。");
    }
    void CloseServer() {
        var p=lanServer; lanServer=null;
        if(p!=null) {try {p.StandardInput.Close(); if(!p.HasExited) p.Kill();} catch {} p.Dispose();}
    }
    void AttachLan(LaunchMonitorForm monitor,LanRoom room) {
        lanMonitor=monitor; hostRoom=room;
        StateLan("等待对局域网开放。校验码 "+room.Code+"   ·   "+room.count+" 个模组");
        monitor.GameFinished+=delegate {if(lanMonitor==monitor) StopLan();};
        monitor.LanLine+=line=>{
            if(line.Contains("[CHAT]") || line.Length>2500 || IsDisposed || !IsHandleCreated) return;
            var m=Regex.Match(line,@"(?:Started serving on (?:\S*:)?|Local game hosted on port |Started LAN server on port )(\d{4,5})\s*$",RegexOptions.IgnoreCase);
            bool ended=line.Contains("Stopping server") || line.Contains("Stopping singleplayer server");
            if(!m.Success && !ended) return;
            try {BeginInvoke((Action)(delegate {
                if(lanMonitor!=monitor || hostRoom!=room) return;
                if(ended) {if(lanServer!=null) StopLan();return;}
                PublishLan(room,Int32.Parse(m.Groups[1].Value));
            }));} catch(InvalidOperationException){}
        };
    }
    async void PublishLan(LanRoom room,int port) {
        if(port<1024 || port>65535 || lanServer!=null) return;
        room.port=port;
        try {
            var nets=Networks();
            if(lanMonitor==null || !GameOwnsPort(lanMonitor.GamePid,port))
                throw new IOException("游戏端口尚未开放。");
            var p=LanProcess(new {op="serve",room=room,nets=nets});
            lanServer=p;
            var line=await p.StandardOutput.ReadLineAsync();
            if(p!=lanServer) return;
            if(line==null) throw new IOException(await p.StandardError.ReadToEndAsync());
            var result=json.Deserialize<LanRoom>(line);
            if(!result.ready) throw new IOException(result.error);
            StateLan("正在共享   ·   校验码 "+room.Code+"   ·   "+room.count+" 个模组\n"+
                String.Join("   ",nets.Select(n=>n.Split('/')[0]+":"+port)));
            while(lanServer==p) {
                await Task.Delay(1800);
                if(lanServer!=p) return;
                if(p.HasExited || lanMonitor==null || !GameOwnsPort(lanMonitor.GamePid,port)) StopLan();
            }
        } catch(Exception e) {if(hostRoom==room){StopLan();MessageBox.Show(this,"发布房间失败，请检查端口 38461 是否被占用。\n"+e.Message);}}
    }
    void JoinLan(LanRoom r) {
        if(installingGamePackage) return;
        if(!IsValidPlayerId(nameBox.Text) && !PromptForPlayerName()) return;
        if(String.Equals(nameBox.Text,r.player,StringComparison.OrdinalIgnoreCase)) {MessageBox.Show(this,"玩家 ID 与房主重复，请改名后加入。");return;}
        GameProfile result=null;
        using(var progress=new OperationProgressForm("加入局域网房间","","","",CancelCurrentOperation)) {
            progress.Run(this,async delegate {
                BeginOperation(false);
                try {
                    var token=operationToken.Token;
                    progress.Report("正在确认房间仍然开放…");
                    var current=await LanCall(new {op="scan",nets=Networks(),target=r.ip},token);
                    if(!current.rooms.Any(x=>x.ticket==r.ticket && x.digest==r.digest && x.port==r.port && x.version==r.version))
                        throw new IOException("房间已关闭或已经更换，请重新搜索。");
                    foreach(var profile in profiles.ToArray()) {
                        if(profile.version!=r.version || String.IsNullOrEmpty(profile.gameDir) || !Directory.Exists(profile.root)) continue;
                        var marker=Path.Combine(profile.root,".zlan-package");
                        if(!File.Exists(marker) || File.ReadAllText(marker)!=r.digest ||
                            !File.Exists(Path.Combine(profile.root,"versions",profile.version,profile.version+".json"))) continue;
                        progress.Report("正在核对已安装实例的模组…");
                        if((await LanCall(new {op="check",game=profile.gameDir,modhash=r.modhash},token)).match) {result=profile;return;}
                    }
                    string dest;
                    using(var choose=new FolderBrowserDialog {Description="选择安装位置，将在此创建独立的局域网游戏实例",SelectedPath=instanceLocationBox.Text}) {
                        if(choose.ShowDialog(progress)!=DialogResult.OK) throw new OperationCanceledException();
                        dest=choose.SelectedPath;
                    }
                    progress.Report("正在连接房主…");
                    var file=await LanCall(new {op="fetch",room=r,nets=Networks()},token,progress);
                    var installed=await Task.Run(()=>GamePackageInstaller.Install(file.path,r.version,dest,null,token,
                        (done,total,msg)=>progress.Report(msg,45+(int)(50*done/Math.Max(1,total)))));
                    File.WriteAllText(Path.Combine(installed.Root,".zlan-package"),r.digest);
                    result=new GameProfile{name="LAN · "+r.player+" · "+r.mc,root=installed.Root,gameDir=installed.GameDirectory,
                        version=installed.Version,source="局域网联机"};
                    AddProfile(result); SaveInstanceMetadata(result); SaveProfiles(); RefreshProfiles();
                    try {File.Delete(file.path);} catch(IOException){}
                } finally {EndOperation();}
            });
            if(progress.Failure!=null || progress.WasCancelled || result==null) return;
        }
        if(SelectProfile(result)) {tabs.SelectedIndex=0;StartGame(r.ip+":"+r.port);}
    }
}
}
