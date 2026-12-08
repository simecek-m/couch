using Couch.Core.Localization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Couch.Core.Pairing;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Couch.Host.Web;

public sealed record VolumeRequest(int? Level, bool? Muted);

public sealed record SettingsPatch(ControllerSettings? Controller, SystemSettings? System, ServerSettings? Server, DeviceAssignments? Devices, AppearanceSettings? Appearance, AppLanguage? Language, PluginSettings? Plugins);

public sealed record AudioOutputRequest(AudioTarget? Target);

public sealed record ClaimRequest(string Key, string Name);

public sealed record PollRequest(string ClaimId, string Secret);

public static class Api
{
    public static bool TokenEquals(string? a, string b) =>
        a is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static bool TryMode(string id, out ModeId mode) => Enum.TryParse(id, ignoreCase: true, out mode) && Enum.IsDefined(mode);

    /// <summary>API for the desktop window (local interface only).</summary>
    public static void MapDesktop(WebApplication app, CouchRuntime rt)
    {
        MapShared(app, rt, ClientKind.Desktop);

        app.MapGet("/api/modes/{id}", (string id) =>
            TryMode(id, out var m) ? Results.Ok(rt.Modes.GetConfig(m)) : Results.NotFound());

        app.MapPut("/api/modes/{id}", (string id, ModeConfig cfg) =>
        {
            if (!TryMode(id, out var m)) return Results.NotFound();
            if (!Enum.IsDefined(cfg.Display) || !Enum.IsDefined(cfg.Audio) || !Enum.IsDefined(cfg.Steam)) return Results.BadRequest();
            rt.Modes.UpdateConfig(m, cfg);
            return Results.Ok(rt.Modes.GetConfig(m));
        });

        app.MapGet("/api/settings", () =>
        {
            var s = rt.Settings.Current;
            return Results.Ok(new { controller = s.Controller, system = s.System, server = s.Server, devices = s.Devices, appearance = s.Appearance, language = s.Language, plugins = s.Plugins });
        });

        app.MapPut("/api/settings", (SettingsPatch patch) =>
        {
            if (patch.Appearance is { } look && (!Enum.IsDefined(look.Mode) || !Enum.IsDefined(look.Color))) return Results.BadRequest();
            if (patch.Language is { } lang && !Enum.IsDefined(lang)) return Results.BadRequest();
            rt.Settings.Update(s =>
            {
                if (patch.Controller is { } c) s.Controller = c;
                if (patch.System is { } sys) s.System = sys;
                if (patch.Server is { } srv) s.Server = srv;
                if (patch.Appearance is { } appearance) s.Appearance = appearance;
                if (patch.Language is { } language) s.Language = language;
                if (patch.Plugins is { } plugins)
                {
                    plugins.Normalize();
                    s.Plugins = plugins;
                }
                if (patch.Devices is { } d)
                {
                    static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
                    s.Devices = new DeviceAssignments
                    {
                        MonitorPath = Clean(d.MonitorPath),
                        TvPath = Clean(d.TvPath),
                        HeadphonesAudioId = Clean(d.HeadphonesAudioId),
                        TvAudioId = Clean(d.TvAudioId),
                    };
                }
            });
            return Results.NoContent();
        });

        app.MapGet("/api/hardware", () => Results.Ok(StateBuilder.Hardware(rt)));

        app.MapPost("/api/pair/start", () =>
        {
            var address = rt.Remote.Address;
            if (!rt.Remote.IsRunning || rt.Remote.Port is null)
                return Results.Conflict(new { error = Texts.RemoteOff });
            if (address is null)
                return Results.Conflict(new { error = Texts.NoHomeNetwork });
            var start = rt.Pairing.Start();
            var url = $"http://{address}:{rt.Remote.Port}/m/pair?t={start.Key}";
            var shortCode = $"{start.ShortCode[..3]}-{start.ShortCode[3..]}";
            return Results.Ok(new { url, shortCode, address = $"{address}:{rt.Remote.Port}", expiresAt = start.ExpiresAt });
        });

        app.MapPost("/api/pair/cancel", () =>
        {
            rt.Pairing.Cancel();
            return Results.NoContent();
        });

        app.MapPost("/api/pair/{id}/approve", (string id) =>
            rt.Pairing.Approve(id) ? Results.NoContent() : Results.NotFound());

        app.MapPost("/api/pair/{id}/reject", (string id) =>
            rt.Pairing.Reject(id) ? Results.NoContent() : Results.NotFound());

        app.MapGet("/api/devices", () =>
        {
            var connected = rt.Hub.ConnectedDevices();
            return Results.Ok(rt.Pairing.Devices.Select(p => new { id = p.Id, name = p.Name, pairedAt = p.PairedAt, lastSeen = p.LastSeen, connected = connected.Contains(p.Id) }));
        });

        app.MapDelete("/api/devices/{id}", (string id) =>
            rt.Pairing.RemoveDevice(id) ? Results.NoContent() : Results.NotFound());

        // Opens the log folder in Explorer (Settings → About). Window only; the phone never opens anything on the PC.
        app.MapPost("/api/logs/open", () =>
        {
            var dir = SettingsStore.LogDirectory;
            Directory.CreateDirectory(dir);
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = false });
            return Results.NoContent();
        });

        // Plugins (Settings → Plugins). Window only: a plugin runs code on the PC, the phone can't add or enable one.
        app.MapPost("/api/plugins/open", () =>
        {
            var dir = rt.Plugins.UserDirectory;
            Directory.CreateDirectory(dir);
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = false });
            return Results.NoContent();
        });

        app.MapPost("/api/plugins/rescan", () =>
        {
            rt.Plugins.Rescan();
            return Results.NoContent();
        });

        app.Map("/ws", async ctx =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await rt.Hub.RunAsync(ws, token => TokenEquals(token, rt.LocalToken) ? (ClientKind.Desktop, null) : null, ctx.RequestAborted);
        });
    }

    /// <summary>API for the phone (LAN server). The device token is verified by middleware.</summary>
    public static void MapPhone(WebApplication app, CouchRuntime rt)
    {
        MapShared(app, rt, ClientKind.Phone);

        app.MapPost("/api/pair/claim", (ClaimRequest req, HttpContext ctx) =>
        {
            var client = ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
            var r = rt.Pairing.Claim(req.Key ?? "", req.Name ?? "", client);
            return r.Error switch
            {
                ClaimError.None => Results.Ok(new { claimId = r.ClaimId, secret = r.Secret, code = r.Code, host = rt.HostName }),
                ClaimError.RateLimited => Results.Json(new { error = Texts.PairRateLimited }, statusCode: 429),
                ClaimError.Busy => Results.Conflict(new { error = Texts.PairBusy }),
                _ => Results.Json(new { error = Texts.PairInvalid }, statusCode: 410),
            };
        });

        app.MapPost("/api/pair/poll", (PollRequest req) =>
        {
            var r = rt.Pairing.Poll(req.ClaimId ?? "", req.Secret ?? "");
            return Results.Ok(new { status = r.Status, code = r.Code, token = r.Token, deviceId = r.DeviceId });
        });

        app.MapGet("/api/pair/info", () => Results.Ok(new { host = rt.HostName, language = rt.Settings.Current.Language }));

        app.Map("/ws", async ctx =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await rt.Hub.RunAsync(ws, token => rt.Pairing.Authenticate(token) is { } p ? (ClientKind.Phone, p.Id) : null, ctx.RequestAborted);
        });
    }

    private static void MapShared(WebApplication app, CouchRuntime rt, ClientKind kind)
    {
        app.MapGet("/api/state", () => Results.Ok(kind == ClientKind.Desktop ? StateBuilder.Desktop(rt) : StateBuilder.Phone(rt)));

        app.MapPost("/api/modes/{id}/activate", async (string id, HttpContext ctx) =>
        {
            if (!TryMode(id, out var m)) return Results.NotFound();
            var source = kind == ClientKind.Desktop ? "desktop" : "phone";
            var result = await rt.Modes.ActivateAsync(m, source, CancellationToken.None);
            return Results.Ok(StateBuilder.Result(result));
        });

        app.MapPut("/api/volume", (VolumeRequest req) =>
        {
            rt.Audio.SetVolume(req.Level, req.Muted);
            return Results.Ok(rt.Audio.GetVolume());
        });

        // Quick switch of the default audio output; the presets stay as they are.
        app.MapPut("/api/audio/output", async (AudioOutputRequest req) =>
        {
            if (req.Target is not { } target || !Enum.IsDefined(target)) return Results.BadRequest();
            var outputs = rt.Audio.GetOutputs();
            var available = target == AudioTarget.Tv ? outputs.Any(o => o.IsTv) : outputs.Any(o => o.IsHeadphones);
            if (!available)
                return Results.Conflict(new { error = target == AudioTarget.Tv ? Texts.TvAudioMissing : Texts.HeadphonesMissing });
            var outcome = await rt.Audio.SetDefaultOutputAsync(target);
            return outcome.Status == StepStatus.Failed
                ? Results.Conflict(new { error = outcome.Message })
                : Results.NoContent();
        });
    }
}
