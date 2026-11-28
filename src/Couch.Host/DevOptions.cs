namespace Couch.Host;

/// <summary>
/// Switches for development and manual testing (environment variables). Not set in normal use.
/// <list type="bullet">
/// <item>COUCH_DATA_DIR – folder for settings and logs instead of %APPDATA%\Couch</item>
/// <item>COUCH_LOCAL_PORT – fixed port of the local interface instead of a random one</item>
/// <item>COUCH_DEV_TOKEN – fixed local token (for opening /app in a browser via #token=…)</item>
/// <item>COUCH_SKIP_FIREWALL=1 – don't create or remove the firewall rule (no UAC prompt)</item>
/// </list>
/// </summary>
internal static class DevOptions
{
    public static string? LocalToken => Env("COUCH_DEV_TOKEN") is { Length: >= 16 } t ? t : null;

    public static int LocalPort => int.TryParse(Env("COUCH_LOCAL_PORT"), out var p) && p is > 0 and < 65536 ? p : 0;

    public static bool SkipFirewall => Env("COUCH_SKIP_FIREWALL") == "1";

    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);
}
