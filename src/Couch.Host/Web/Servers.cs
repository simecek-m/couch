using System.Net;
using System.Reflection;
using Couch.Core.Localization;
using Couch.Host.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Couch.Host.Web;

internal static class WebShared
{
    private static readonly Lazy<IFileProvider> Files = new(() =>
    {
        try { return new ManifestEmbeddedFileProvider(Assembly.GetExecutingAssembly(), "wwwroot"); }
        catch (InvalidOperationException) { return new NullFileProvider(); }
    });

    public static WebApplication Build(CouchRuntime rt, Action<WebApplicationBuilder> configure)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Production",
        });
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(rt.LoggerFactory);
        builder.Services.ConfigureHttpJsonOptions(o => Couch.Core.Settings.CouchJson.Configure(o.SerializerOptions));
        configure(builder);
        return builder.Build();
    }

    public static void UseStatic(WebApplication app, string spaRoot)
    {
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".webmanifest"] = "application/manifest+json";
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = Files.Value,
            ContentTypeProvider = types,
            OnPrepareResponse = ctx =>
            {
                // Files in /assets have a content hash in their name, so they can be cached forever.
                ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            },
        });
        // Routing after static files: otherwise the SPA fallback would shadow real files (manifest).
        app.UseRouting();

        app.MapGet("/", () => Results.Redirect($"/{spaRoot}/"));
        // SPA: every path under /app or /m returns index.html, React does the routing.
        app.MapFallback($"/{spaRoot}/{{**path}}", (HttpContext ctx) =>
        {
            var file = Files.Value.GetFileInfo($"{spaRoot}/index.html");
            if (!file.Exists) return Results.Problem("The web UI is missing from the build (run npm run build in Couch.Web).", statusCode: 500);
            ctx.Response.Headers.CacheControl = "no-cache";
            return Results.Stream(file.CreateReadStream(), "text/html; charset=utf-8");
        });
    }

    public static string? BearerToken(HttpRequest req)
    {
        var h = req.Headers.Authorization.ToString();
        return h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h[7..].Trim() : null;
    }

    public static int BoundPort(WebApplication app)
    {
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        return new Uri(addresses.First()).Port;
    }
}

/// <summary>
/// Local interface for the desktop window: 127.0.0.1 only, on a random port, always running.
/// Every API request must carry the local token the Host passed to WebView2.
/// </summary>
public sealed class LocalServer(CouchRuntime rt)
{
    private WebApplication? _app;

    public int Port { get; private set; }

    public async Task StartAsync()
    {
        var app = WebShared.Build(rt, b => b.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, DevOptions.LocalPort)));
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path;
            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/ws"))
            {
                var remote = ctx.Connection.RemoteIpAddress;
                if (remote is null || !IPAddress.IsLoopback(remote))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                if (path.StartsWithSegments("/api") && !Api.TokenEquals(WebShared.BearerToken(ctx.Request), rt.LocalToken))
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }
            await next();
        });

        Api.MapDesktop(app, rt);
        WebShared.UseStatic(app, "app");

        await app.StartAsync();
        Port = WebShared.BoundPort(app);
        _app = app;
        rt.LoggerFactory.CreateLogger<LocalServer>().LogInformation("Local interface at http://127.0.0.1:{Port}/app/", Port);
    }

    public async Task StopAsync()
    {
        if (_app is null) return;
        using (var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(2))) await _app.StopAsync(stopCts.Token);
        await _app.DisposeAsync();
        _app = null;
    }
}

/// <summary>
/// Server for the phone on the home network. Off = stopped listener, not listening on any port.
/// Accepts requests only from private ranges and, except for pairing, only with a paired token.
/// </summary>
public sealed class RemoteServer(CouchRuntime rt)
{
    private readonly ILogger _log = rt.LoggerFactory.CreateLogger<RemoteServer>();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;

    public event Action? Changed;

    public bool IsRunning => _app is not null;
    public int? Port { get; private set; }
    public string? Error { get; private set; }

    private (string? Value, long At)? _address;

    /// <summary>The LAN address at which the phone sees the PC (for the QR code). The interface list is cached for 30 s.</summary>
    public string? Address
    {
        get
        {
            if (_address is { } cached && Environment.TickCount64 - cached.At < 30_000) return cached.Value;
            var value = NetworkInfo.LanAddress()?.ToString();
            _address = (value, Environment.TickCount64);
            return value;
        }
    }

    public async Task StartAsync(int port, bool ensureFirewall)
    {
        await _gate.WaitAsync();
        try
        {
            if (_app is not null) return;
            Error = null;
            if (ensureFirewall && !DevOptions.SkipFirewall && !await Firewall.EnsureAsync(port, _log))
                Error = Texts.FirewallFailed;

            var app = WebShared.Build(rt, b => b.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Any, port)));
            app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

            app.Use(async (ctx, next) =>
            {
                if (!NetworkInfo.IsPrivate(ctx.Connection.RemoteIpAddress))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                var path = ctx.Request.Path;
                if (path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/pair"))
                {
                    var phone = rt.Pairing.Authenticate(WebShared.BearerToken(ctx.Request));
                    if (phone is null)
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return;
                    }
                    ctx.Items["phone"] = phone;
                }
                await next();
            });

            Api.MapPhone(app, rt);
            WebShared.UseStatic(app, "m");

            try
            {
                await app.StartAsync();
            }
            catch (Exception ex)
            {
                await app.DisposeAsync();
                _log.LogError(ex, "Phone server can't start on port {Port}", port);
                Error = Texts.PortUnavailable(port);
                return;
            }
            _app = app;
            Port = port;
            _log.LogInformation("Phone server running on port {Port} ({Address})", port, Address);
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_app is null) return;
            using (var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(2))) await _app.StopAsync(stopCts.Token);
            await _app.DisposeAsync();
            _app = null;
            Port = null;
            Error = null;
            _log.LogInformation("Phone server stopped");
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }
}
