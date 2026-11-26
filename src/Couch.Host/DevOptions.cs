namespace Couch.Host;

/// <summary>
/// Přepínače pro vývoj a ruční testování (proměnné prostředí). V běžném provozu nejsou nastavené.
/// <list type="bullet">
/// <item>COUCH_DATA_DIR – složka s nastavením a logy místo %APPDATA%\Couch</item>
/// <item>COUCH_LOCAL_PORT – pevný port lokálního rozhraní místo náhodného</item>
/// <item>COUCH_DEV_TOKEN – pevný lokální token (pro otevření /app v prohlížeči přes #token=…)</item>
/// <item>COUCH_SKIP_FIREWALL=1 – nevytvářet ani neodebírat pravidlo firewallu (žádná výzva UAC)</item>
/// </list>
/// </summary>
internal static class DevOptions
{
    public static string? LocalToken => Env("COUCH_DEV_TOKEN") is { Length: >= 16 } t ? t : null;

    public static int LocalPort => int.TryParse(Env("COUCH_LOCAL_PORT"), out var p) && p is > 0 and < 65536 ? p : 0;

    public static bool SkipFirewall => Env("COUCH_SKIP_FIREWALL") == "1";

    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);
}
