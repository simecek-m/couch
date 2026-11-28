using Couch.Core.Settings;

namespace Couch.Core.Localization;

/// <summary>
/// Hlášky, které vznikají na PC (lišta, chyby API, výsledky kroků). Texty webového rozhraní jsou v Couch.Web/src/shared/i18n.tsx.
/// Jazyk nastavuje CouchRuntime podle nastavení.
/// </summary>
public static class Texts
{
    /// <summary>Do načtení nastavení (chyba při startu) podle jazyka Windows.</summary>
    public static AppLanguage Current { get; set; } = CouchSettings.DefaultLanguage();

    private static string T(string cs, string en) => Current == AppLanguage.En ? en : cs;

    // Lišta
    public static string ModeName(ModeId id) => id == ModeId.Couch ? T("Televize", "Television") : T("Počítač", "Computer");
    public static string TrayOpen => T("Otevřít", "Open");
    public static string TrayExit => T("Ukončit", "Quit");
    public static string TrayNoPreset => T("žádný preset", "no preset");
    public static string TraySwitching => T("Couch – přepínám…", "Couch – switching…");
    public static string PresetPartial(ModeId id) => T($"Preset {ModeName(id)} se nepřepnul celý", $"The {ModeName(id)} preset didn't fully switch");
    public static string StepDisplay => T("Obraz", "Display");
    public static string StepAudio => T("Zvuk", "Sound");
    public static string StepSteam => "Steam";

    // Okno a start
    public static string WebViewMissing => T(
        "Couch potřebuje Microsoft Edge WebView2 Runtime, který na tomto PC chybí.\n\nOtevřít stránku pro stažení?",
        "Couch needs the Microsoft Edge WebView2 Runtime, which is missing on this PC.\n\nOpen the download page?");
    public static string WindowFailed(string message) => T($"Okno Couche nejde zobrazit: {message}", $"The Couch window can't be shown: {message}");
    public static string StartFailed(string message, string logDir) => T(
        $"Couch se nepodařilo spustit:\n\n{message}\n\nPodrobnosti jsou v {logDir}.",
        $"Couch failed to start:\n\n{message}\n\nDetails are in {logDir}.");

    // API a server pro telefon
    public static string RemoteOff => T("Nejdřív zapni Ovládání z telefonu.", "Turn on Phone control first.");
    public static string NoHomeNetwork => T("PC není připojené k domácí síti.", "The PC isn't connected to a home network.");
    public static string PairRateLimited => T("Moc pokusů, zkus to za minutu.", "Too many attempts, try again in a minute.");
    public static string PairBusy => T("Na PC už čeká jiné párování.", "Another pairing is already waiting on the PC.");
    public static string PairInvalid => T(
        "Kód nesedí, vypršel nebo už byl použitý. Otevři párování na PC znovu.",
        "The code is wrong, expired or already used. Start pairing on the PC again.");
    public static string FirewallFailed => T(
        "Pravidlo firewallu se nepodařilo vytvořit, telefon se možná nepřipojí. Povol Couch ve Windows Firewallu pro privátní sítě.",
        "The firewall rule couldn't be created, so the phone may not connect. Allow Couch in Windows Firewall for private networks.");
    public static string PortUnavailable(int port) => T(
        $"Port {port} je obsazený nebo nedostupný. Změň ho v nastavení (server.port).",
        $"Port {port} is in use or unavailable. Change it in the settings file (server.port).");

    // Kroky aktivace
    public static string MonitorMissing => T("Monitor není připojený. Zkontroluj kabel nebo přiřazení v Nastavení.", "The monitor isn't connected. Check the cable or the assignment in Settings.");
    public static string TvMissing => T("TV není připojená nebo zapnutá. Zapni ji a zkus to znovu.", "The TV isn't connected or turned on. Turn it on and try again.");
    public static string DisplayNoConfig => T("Pro požadované displeje nejde sestavit konfiguraci (málo výstupů grafiky?).", "No configuration fits the requested displays (not enough GPU outputs?).");
    public static string DisplayRefused(int code) => T($"Windows odmítl přepnout displeje (kód {code}).", $"Windows refused to switch displays (code {code}).");
    public static string DisplayMismatch => T("Přepnutí proběhlo, ale aktivní displeje neodpovídají. Je TV na správném vstupu?", "Switched, but the active displays don't match. Is the TV on the right input?");
    public static string TvAudioMissing => T("Zvukový výstup TV se neobjevil. Je TV zapnutá a přiřazená v Nastavení?", "The TV sound output didn't appear. Is the TV on and assigned in Settings?");
    public static string HeadphonesMissing => T("Sluchátka nejsou připojená nebo přiřazená v Nastavení.", "The headphones aren't connected or assigned in Settings.");
    public static string SteamStarting => T("Steam se spouští", "Steam is starting");
    public static string SteamClosing => T("Steam se ukončuje", "Steam is quitting");
    public static string SteamMissing => T("Steam není nainstalovaný nebo nemá zaregistrované odkazy steam://.", "Steam isn't installed or hasn't registered steam:// links.");
}
