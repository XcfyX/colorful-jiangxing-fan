using System;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FanSilencer;

/// <summary>本机回环 HTTP 控制与遥测 API (仅监听 127.0.0.1，支持脚本/手机自动化联调)。</summary>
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
            Logger.Info($"本机 HTTP 控制 API 已启动: http://127.0.0.1:{port}/status");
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
            object payload;

            if (path is "" or "/status")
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
                payload = new { error = "not_found", endpoints = new[] { "/status", "/profile?name=NightSilent|DayBalanced|Performance", "/turbo", "/trim" } };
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
}
