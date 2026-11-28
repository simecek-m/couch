using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Couch.Host.Web;

public static class WebJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        CouchJson.Configure(o);
        return o;
    }
}

public enum ClientKind { Desktop, Phone }

/// <summary>
/// WebSocket connections with clients. The server sends the state after every change (coalesced), the phone sends
/// mouse and keyboard input. A browser can't set a header on a WebSocket, so the client authenticates with the first message
/// <c>{t:'auth', token}</c>.
/// </summary>
public sealed class StateHub : IDisposable
{
    private static readonly TimeSpan AuthTimeout = TimeSpan.FromSeconds(5);
    private const int MaxMessage = 16 * 1024;

    private readonly CouchRuntime _rt;
    private readonly ILogger _log;
    private readonly ConcurrentDictionary<Guid, Client> _clients = new();
    private readonly System.Threading.Timer _flush;
    private int _pending;

    private sealed class Client(WebSocket socket, ClientKind kind, string? deviceId)
    {
        public WebSocket Socket { get; } = socket;
        public ClientKind Kind { get; } = kind;
        public string? DeviceId { get; } = deviceId;
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    public StateHub(CouchRuntime rt, ILogger<StateHub> log)
    {
        _rt = rt;
        _log = log;
        _flush = new System.Threading.Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public IReadOnlySet<string> ConnectedDevices() =>
        _clients.Values.Where(c => c.DeviceId is not null).Select(c => c.DeviceId!).ToHashSet();

    /// <summary>Something changed: broadcast the state within 40 ms, several changes at once are coalesced.</summary>
    public void NotifyChanged()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0) _flush.Change(40, Timeout.Infinite);
    }

    private void Flush()
    {
        Interlocked.Exchange(ref _pending, 0);
        if (_clients.IsEmpty) return;
        byte[]? desktop = null, phone = null;
        foreach (var (id, c) in _clients)
        {
            var payload = c.Kind == ClientKind.Desktop
                ? desktop ??= Serialize(new { t = "state", state = StateBuilder.Desktop(_rt) })
                : phone ??= Serialize(new { t = "state", state = StateBuilder.Phone(_rt) });
            _ = SendAsync(id, c, payload);
        }
    }

    private static byte[] Serialize(object o) => JsonSerializer.SerializeToUtf8Bytes(o, WebJson.Options);

    private async Task SendAsync(Guid id, Client c, byte[] payload)
    {
        if (c.Socket.State != WebSocketState.Open) return;
        await c.SendLock.WaitAsync();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await c.Socket.SendAsync(payload, WebSocketMessageType.Text, true, cts.Token);
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Sending the state to a client failed");
            _clients.TryRemove(id, out _);
            c.Socket.Abort();
        }
        finally
        {
            c.SendLock.Release();
        }
    }

    public void DisconnectDevice(string deviceId)
    {
        foreach (var (id, c) in _clients)
        {
            if (c.DeviceId != deviceId) continue;
            _clients.TryRemove(id, out _);
            _ = Task.Run(async () =>
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await c.Socket.CloseAsync((WebSocketCloseStatus)4401, "Device removed", cts.Token);
                }
                catch { /* the connection is already gone */ }
                c.Socket.Abort();
            });
        }
        NotifyChanged();
    }

    /// <summary>Serves one connection. authenticate returns (kind, device id) or null.</summary>
    public async Task RunAsync(WebSocket ws, Func<string?, (ClientKind Kind, string? DeviceId)?> authenticate, CancellationToken ct)
    {
        var buffer = new byte[MaxMessage];

        (ClientKind Kind, string? DeviceId)? who;
        using (var authCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            authCts.CancelAfter(AuthTimeout);
            try
            {
                var first = await ReceiveText(ws, buffer, authCts.Token);
                who = first is null ? null : authenticate(ReadAuthToken(first));
            }
            catch (OperationCanceledException)
            {
                who = null;
            }
        }
        if (who is null)
        {
            await CloseQuietly(ws, (WebSocketCloseStatus)4401, "Unauthenticated");
            return;
        }

        var id = Guid.NewGuid();
        var client = new Client(ws, who.Value.Kind, who.Value.DeviceId);
        _clients[id] = client;
        _log.LogInformation("Client connected: {Kind} {Device}", client.Kind, client.DeviceId);
        if (client.DeviceId is not null) NotifyChanged();

        try
        {
            var state = client.Kind == ClientKind.Desktop ? StateBuilder.Desktop(_rt) : StateBuilder.Phone(_rt);
            await SendAsync(id, client, Serialize(new { t = "state", state }));

            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var text = await ReceiveText(ws, buffer, ct);
                if (text is null) break;
                if (client.Kind == ClientKind.Phone) HandleInput(text);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // The client vanished (locked phone, lost Wi-Fi).
        }
        finally
        {
            _clients.TryRemove(id, out _);
            _log.LogInformation("Client disconnected: {Kind} {Device}", client.Kind, client.DeviceId);
            if (client.DeviceId is not null) NotifyChanged();
            await CloseQuietly(ws, WebSocketCloseStatus.NormalClosure, "");
        }
    }

    private static string? ReadAuthToken(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("t", out var t) && t.GetString() == "auth" && root.TryGetProperty("token", out var tok))
                return tok.GetString();
        }
        catch (JsonException) { }
        return null;
    }

    private void HandleInput(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var m = doc.RootElement;
            var input = _rt.Input;
            switch (m.GetProperty("t").GetString())
            {
                case "move":
                    input.Move(Num(m, "dx"), Num(m, "dy"));
                    break;
                case "button":
                    input.Button(Btn(m), m.GetProperty("down").GetBoolean());
                    break;
                case "click":
                    var b = Btn(m);
                    input.Button(b, true);
                    input.Button(b, false);
                    break;
                case "scroll":
                    input.Scroll(Num(m, "dy"));
                    break;
                case "text":
                    input.Text(m.GetProperty("s").GetString() ?? "");
                    break;
                case "key":
                    input.Key(m.GetProperty("combo").GetString() ?? "");
                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            _log.LogDebug("Invalid input message: {Message}", ex.Message);
        }
    }

    private static double Num(JsonElement m, string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static MouseButton Btn(JsonElement m) =>
        m.TryGetProperty("b", out var b) && b.GetString() == "right" ? MouseButton.Right : MouseButton.Left;

    private static async Task<string?> ReceiveText(WebSocket ws, byte[] buffer, CancellationToken ct)
    {
        var count = 0;
        while (true)
        {
            if (count >= buffer.Length) throw new WebSocketException("Message too large");
            var r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), ct);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            count += r.Count;
            if (r.EndOfMessage) break;
        }
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    private static async Task CloseQuietly(WebSocket ws, WebSocketCloseStatus status, string reason)
    {
        try
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await ws.CloseAsync(status, reason, cts.Token);
            }
        }
        catch { /* already closed */ }
    }

    public void Dispose() => _flush.Dispose();
}
