using System.Net;
using System.Reflection;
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
                // Soubory v /assets mají v názvu hash obsahu, můžou se cachovat natrvalo.
                ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            },
        });
        // Routing až po statických souborech: jinak SPA fallback přebije skutečné soubory (manifest).
        app.UseRouting();

        app.MapGet("/", () => Results.Redirect($"/{spaRoot}/"));
        // SPA: všechny cesty pod /app nebo /m vrátí index.html, směrování si udělá React.
        app.MapFallback($"/{spaRoot}/{{**path}}", (HttpContext ctx) =>
        {
            var file = Files.Value.GetFileInfo($"{spaRoot}/index.html");
            if (!file.Exists) return Results.Problem("Webové rozhraní chybí v sestavení (spusť npm run build v Couch.Web).", statusCode: 500);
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
/// Lokální rozhraní pro desktopové okno: jen 127.0.0.1 na náhodném portu, běží vždy.
/// Každý požadavek na API musí nést lokální token, který Host předal WebView2.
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
        rt.LoggerFactory.CreateLogger<LocalServer>().LogInformation("Lokální rozhraní na http://127.0.0.1:{Port}/app/", Port);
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
/// Server pro telefon na domácí síti. Vypnutý = zastavený listener, neposlouchá na žádném portu.
/// Přijímá jen požadavky z privátních rozsahů a kromě párování jen se spárovaným tokenem.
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

    /// <summary>LAN adresa, na které je PC z telefonu vidět (pro QR kód). Výpis rozhraní se drží 30 s.</summary>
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
                Error = "Pravidlo firewallu se nepodařilo vytvořit, telefon se možná nepřipojí. Povol Couch ve Windows Firewallu pro privátní sítě.";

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
                _log.LogError(ex, "Server pro telefon nejde spustit na portu {Port}", port);
                Error = $"Port {port} je obsazený nebo nedostupný. Změň ho v nastavení (server.port).";
                return;
            }
            _app = app;
            Port = port;
            _log.LogInformation("Server pro telefon běží na portu {Port} ({Address})", port, Address);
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
            _log.LogInformation("Server pro telefon zastaven");
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }
}
