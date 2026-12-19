"""LAN page for the macOS web view."""
PAGE = """
<section class="page" id="page-lan">
<style>
#page-lan .roomsGrid{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.1fr);gap:18px;padding:22px 24px 12px}
#page-lan article{min-width:0;padding:20px;background:white;border:1px solid var(--hair);border-radius:13px;display:flex;flex-direction:column;gap:14px}
#page-lan h3{font-size:16px;display:flex;align-items:center;gap:9px}
#page-lan h3 svg{color:var(--blue)}
#page-lan .pair{display:flex;align-items:center;gap:9px;flex-wrap:wrap}
#page-lan input[type=text]{flex:1 1 118px;width:100%}
#page-lan .readout{font-size:13px;color:var(--blue-deep);background:var(--blue-wash);border-radius:8px;padding:12px;line-height:1.65;overflow-wrap:anywhere}
#page-lan .note{overflow-wrap:anywhere}
#page-lan .foot{padding:0 26px 18px}
#macRooms{display:grid;gap:8px;max-height:42vh;overflow:auto}
#macRooms button{display:flex;align-items:center;justify-content:space-between;gap:8px;text-align:left;white-space:normal;height:auto;min-height:56px;padding:10px 12px;overflow-wrap:anywhere}
#macRooms small{display:block;font:12px/1.6 var(--mono);color:var(--sub)}
#macRooms strong{color:var(--blue)}
@media(max-width:820px){#page-lan .roomsGrid{grid-template-columns:1fr}}
</style>
<div class="roomsGrid">
<article>
<h3><svg class="ic"><use href="#i-lan"/></svg><span data-en="Host a room">创建房间</span></h3>
<div class="readout" aria-live="polite"><b id="macGame"></b><div id="macStatus"></div><div id="macAddress" class="mono"></div></div>
<p class="note" data-en="In a single-player world, press Esc → Open to LAN. Enter the port shown in chat.">进入单人世界，按 Esc → 对局域网开放，填入聊天栏显示的端口。</p>
<div id="macStart"><label class="pair note"><input id="macHelper" type="checkbox">OfflineLAN · Fabric + API</label>
<div class="pair" style="margin-top:12px"><button class="btn primary" id="macHost" data-en="Start as host">启动游戏并开房</button>
<button class="btn" id="macExport" data-cmd="exportLan" data-en="Export ZIP">导出联机包</button></div></div>
<div class="pair" id="macAttach"><input id="macPort" class="mono" type="text" inputmode="numeric" maxlength="5" aria-label="LAN port" placeholder="1024 – 65535">
<button class="btn primary" id="macPublish" data-en="Share room">发布房间</button></div>
<button class="btn" id="macStop" data-cmd="stopRoom" data-en="Stop sharing">停止共享</button>
</article>
<article><h3><svg class="ic"><use href="#i-refresh"/></svg><span data-en="Join a room">加入房间</span></h3>
<div class="pair"><input type="text" id="macIP" class="mono" aria-label="Host IPv4" placeholder="房主 IPv4（可选）">
<button class="btn primary" id="macSearch" data-en="Search">搜索房间</button></div>
<div class="note" id="macSearchStatus" aria-live="polite"></div>
<div id="macRooms"></div>
</article></div>
<p class="note foot" data-en="Share only on trusted networks. Devices on your subnet can download mods and configs. Verify the room code before joining. Stop sharing ends pack distribution only.">仅在可信网络共享。同一子网的设备可下载模组与配置，加入前请与房主核对校验码。停止共享只会关闭联机包分发，结束游戏联机请退出世界。</p>
</section>"""

SCRIPT = """
  $("macHost").onclick=()=>send("host",{helper:$("macHelper").checked});
  $("macSearch").onclick=()=>send("scanLan",{target:$("macIP").value.trim()});
  $("macPublish").onclick=()=>send("publish",{port:$("macPort").value.trim()});
  $("macIP").onkeydown=e=>{if(e.key==="Enter")$("macSearch").click()};
  $("macPort").onkeydown=e=>{if(e.key==="Enter")$("macPublish").click()};
  var lastPort=0;
  function renderRooms(s){
    var en=s.lang==="en", l=s.lan;
    document.querySelectorAll("#page-lan [data-en]").forEach(el=>{
      if(!el.dataset.zh)el.dataset.zh=el.textContent;
      el.textContent=en?el.dataset.en:el.dataset.zh;
    });
    $("macGame").textContent=l.running?(en?"Running · ":"运行中 · ")+l.running:(s.version||(en?"Select a game":"请先选择游戏实例"));
    $("macStatus").textContent=l.status||(en?"Game not running":"游戏未启动");
    $("macAddress").textContent=l.address;
    $("macStart").hidden=!!l.running;
    $("macHost").disabled=$("macExport").disabled=s.busy||!s.version;
    $("macAttach").hidden=!l.running||!!l.address;
    $("macStop").hidden=!l.address&&!l.waiting;
    $("macPublish").disabled=l.preparing;
    if(lastPort!==l.port||!l.running){$("macPort").value=l.port||"";lastPort=l.port;}
    $("macIP").placeholder=en?"Host IPv4 (optional)":"房主 IPv4（可选）";
    $("macSearch").disabled=l.searching;
    $("macSearchStatus").textContent=l.search||(en?"Leave blank to discover nearby rooms.":"留空搜索附近房间，或输入房主的局域网 IP。");
    $("macRooms").textContent="";
    s.rooms.forEach((r,i)=>{
      const btn=document.createElement("button"), title=document.createElement("span"),info=document.createElement("small"),join=document.createElement("strong");
      btn.className="btn";title.textContent=r.player+" · "+r.mc+" · "+r.count+(en?" mods":" 个模组");
      info.textContent=r.ip+":"+r.port+" · "+r.code;
      title.appendChild(info);join.textContent=en?"Join":"加入";btn.append(title,join);
      btn.disabled=s.busy||l.searching;
      btn.onclick=()=>send("join",{i:i,code:r.code});$("macRooms").appendChild(btn);
    });
  }
"""
