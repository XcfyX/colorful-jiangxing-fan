using System;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FanSilencer;

internal sealed class LocalApiServer : IDisposable
{
    private HttpListener _listener;
    private CancellationTokenSource _cts;
    private readonly Func<object> _getStatus;
    private readonly Action<string> _setProfile;
    private readonly Action _toggleTurbo;
    private readonly Func<int> _trimRam;

    public int Port { get; private set; }
    public bool Running => _listener?.IsListening == true;

    public LocalApiServer(Func<object> getStatus, Action<string> setProfile, Action toggleTurbo, Func<int> trimRam)
    {
        _getStatus = getStatus;
        _setProfile = setProfile;
        _toggleTurbo = toggleTurbo;
        _trimRam = trimRam;
    }

    public void Start(int port)
    {
        if (port <= 0) return;
        Port = port;
        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _cts = new CancellationTokenSource();
            Task.Run(() => Loop(_cts.Token));
            Logger.Info($"本机 Web 控制台与 API 已启动: http://127.0.0.1:{port}/");
        }
        catch (Exception ex)
        {
            Logger.Error($"本机 HTTP API 启动失败 (端口 {port}): " + ex.Message);
        }
    }

    private async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener?.IsListening == true)
        {
            try
            {
                var ctx = await _listener.GetContextAsync();
                _ = Task.Run(() => Handle(ctx), ct);
            }
            catch { break; }
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            string path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
            if (path == "")
            {
                byte[] html = Encoding.UTF8.GetBytes(DashboardHtml);
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = html.Length;
                ctx.Response.OutputStream.Write(html, 0, html.Length);
                ctx.Response.OutputStream.Close();
                return;
            }

            object payload;
            if (path == "/status")
            {
                payload = _getStatus();
            }
            else if (path == "/profile")
            {
                string name = ctx.Request.QueryString["name"] ?? "";
                _setProfile(name);
                payload = new { ok = true, profile = name };
            }
            else if (path == "/turbo")
            {
                _toggleTurbo();
                payload = new { ok = true, action = "turbo_toggled" };
            }
            else if (path == "/trim")
            {
                int freed = _trimRam();
                payload = new { ok = true, freedMb = freed };
            }
            else
            {
                ctx.Response.StatusCode = 404;
                payload = new { error = "not_found" };
            }

            byte[] buf = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }));
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
            ctx.Response.OutputStream.Close();
        }
        catch { }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); _listener?.Close(); } catch { }
    }

    private const string DashboardHtml = """
<!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>X15 Control · Web Dashboard</title>
<style>
*{box-sizing:border-box;margin:0;padding:0;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI","Microsoft YaHei UI",sans-serif}
body{background:#111214;color:#edf0f5;padding:24px;max-width:720px;margin:0 auto}
header{display:flex;justify-content:space-between;align-items:center;padding-bottom:16px;border-bottom:1px solid #282c36;margin-bottom:20px}
h1{font-size:18px;font-weight:700;letter-spacing:-.2px}
.badge{font-size:12px;color:#22c55e;background:#132a1c;padding:4px 10px;border-radius:99px;border:1px solid #1e4d2e}
.grid{display:grid;grid-template-columns:1fr 1fr;gap:14px;margin-bottom:18px}
.card{background:#181a1f;border:1px solid #282c36;border-radius:12px;padding:16px}
.lbl{font-size:12px;color:#8a93a2;display:flex;justify-content:space-between;margin-bottom:8px}
.val{font-size:30px;font-weight:700;font-variant-numeric:tabular-nums}
.sub{font-size:12px;color:#8a93a2;margin-top:4px}
.bar{height:5px;background:#232730;border-radius:3px;margin-top:10px;overflow:hidden}
.fill{height:100%;background:#3b82f6;transition:width .4s}
.fill.g{background:#22c55e}
.row{display:flex;gap:10px;flex-wrap:wrap;margin-top:12px}
button{flex:1;min-width:120px;background:#181a1f;color:#edf0f5;border:1px solid #282c36;border-radius:9px;padding:11px 14px;font-size:13px;font-weight:600;cursor:pointer;transition:.15s}
button:hover{background:#20242c;border-color:#3b82f6}
button.act{background:#182a44;border-color:#3b82f6;color:#fff}
button.cyan{border-color:#06b6d4;color:#67e8f9}
#msg{font-size:12px;color:#8a93a2;margin-top:14px;min-height:18px}
</style></head><body>
<header><h1>X15 Control · v6.0</h1><span id="st" class="badge">连接中…</span></header>
<div class="grid">
  <div class="card"><div class="lbl"><span>CPU</span><span id="cEc">EC --°</span></div><div class="val" id="cT">--°</div><div class="sub" id="cR">--% · -- RPM</div><div class="bar"><div id="cB" class="fill" style="width:0"></div></div></div>
  <div class="card"><div class="lbl"><span>GPU</span><span id="pwr">--</span></div><div class="val" id="gT">--°</div><div class="sub" id="gR">--% · -- RPM</div><div class="bar"><div id="gB" class="fill g" style="width:0"></div></div></div>
</div>
<div class="card">
  <div class="lbl"><span>性能与风扇联动</span><span id="ram">RAM --%</span></div>
  <div class="row">
    <button id="bNight" onclick="setP('NightSilent')">夜间极静</button>
    <button id="bBal" onclick="setP('DayBalanced')">日间均衡</button>
    <button id="bPerf" onclick="setP('Performance')">满血性能</button>
  </div>
  <div class="row">
    <button class="cyan" onclick="act('/turbo','强冷 60s 已切换')">强冷 60s</button>
    <button onclick="act('/trim','内存释放完成')">释放内存</button>
  </div>
  <div id="msg"></div>
</div>
<script>
async function poll(){
  try{
    const d=await (await fetch('/status')).json();
    document.getElementById('st').textContent=d.turboRemainSec>0?`强冷 ${d.turboRemainSec}s`:d.summary;
    document.getElementById('cT').textContent=(d.cpuTempDts>=0?d.cpuTempDts:d.cpuTempEc)+'°';
    document.getElementById('cEc').textContent='EC '+d.cpuTempEc+'°';
    document.getElementById('cR').textContent=d.cpuDutyPct+'% · '+d.cpuRpm+' RPM';
    document.getElementById('cB').style.width=d.cpuDutyPct+'%';
    document.getElementById('gT').textContent=d.gpuTemp+'°';
    document.getElementById('gR').textContent=d.gpuDutyPct+'% · '+d.gpuRpm+' RPM';
    document.getElementById('gB').style.width=d.gpuDutyPct+'%';
    document.getElementById('ram').textContent=`RAM ${d.ramPct}% (${d.ramUsedGb}/${d.ramTotalGb}G)`;
    document.getElementById('pwr').textContent=(d.acPlugged?'AC ':'BAT ')+d.batteryPct+'%';
    ['bNight','bBal','bPerf'].forEach(id=>document.getElementById(id).classList.remove('act'));
    if(d.profile==='NightSilent')document.getElementById('bNight').classList.add('act');
    if(d.profile==='DayBalanced')document.getElementById('bBal').classList.add('act');
    if(d.profile==='Performance')document.getElementById('bPerf').classList.add('act');
  }catch(e){}
}
async function setP(n){await fetch('/profile?name='+n,{method:'POST'});document.getElementById('msg').textContent='已发送切档指令: '+n;setTimeout(poll,400);}
async function act(u,t){const r=await (await fetch(u,{method:'POST'})).json();document.getElementById('msg').textContent=r.freedMb!==undefined?`${t}（释放 ${r.freedMb} MB）`:t;setTimeout(poll,400);}
poll();setInterval(poll,2000);
</script></body></html>
""";
}
