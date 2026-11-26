using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Couch.Host.Platform;

/// <summary>Spuštění po přihlášení přes HKCU\...\Run.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "Couch";
    public const string TrayArg = "--tray";

    public static void Apply(bool enabled, ILogger log)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                var exe = Environment.ProcessPath!;
                var value = $"\"{exe}\" {TrayArg}";
                if (key.GetValue(ValueName) as string != value) key.SetValue(ValueName, value);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Nastavení spuštění po přihlášení selhalo");
        }
    }
}

/// <summary>Pravidlo Windows Firewallu pro server telefonu, jen pro privátní profil.</summary>
public static class Firewall
{
    public const string RuleName = "Couch Remote Control";

    public static bool RuleExists()
    {
        var (code, _) = RunNetsh($"advfirewall firewall show rule name=\"{RuleName}\"", elevated: false);
        return code == 0;
    }

    /// <summary>Vytvoří pravidlo. Bez práv správce si Windows řekne o potvrzení (UAC).</summary>
    public static Task<bool> EnsureAsync(int port, ILogger log) => Task.Run(() =>
    {
        try
        {
            if (RuleExists())
            {
                // Pravidlo se starým portem nahradit.
                RunNetsh($"advfirewall firewall delete rule name=\"{RuleName}\"", elevated: !IsAdmin());
            }
            var exe = Environment.ProcessPath!;
            var args = $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={port} profile=private program=\"{exe}\" enable=yes";
            var (code, output) = RunNetsh(args, elevated: !IsAdmin());
            if (code != 0) log.LogWarning("Pravidlo firewallu se nepodařilo vytvořit ({Code}): {Output}", code, output);
            else log.LogInformation("Pravidlo firewallu vytvořeno pro port {Port}", port);
            return code == 0;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Pravidlo firewallu se nepodařilo vytvořit");
            return false;
        }
    });

    public static Task RemoveAsync(ILogger log) => Task.Run(() =>
    {
        try
        {
            if (!RuleExists()) return;
            var (code, _) = RunNetsh($"advfirewall firewall delete rule name=\"{RuleName}\"", elevated: !IsAdmin());
            log.LogInformation("Pravidlo firewallu odebráno ({Code})", code);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Pravidlo firewallu se nepodařilo odebrat");
        }
    });

    private static (int Code, string Output) RunNetsh(string args, bool elevated)
    {
        var psi = new ProcessStartInfo("netsh.exe", args) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        if (elevated)
        {
            psi.UseShellExecute = true;
            psi.Verb = "runas";
        }
        else
        {
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
        }
        try
        {
            using var p = Process.Start(psi)!;
            var output = elevated ? "" : p.StandardOutput.ReadToEnd();
            p.WaitForExit(30_000);
            return (p.ExitCode, output.Trim());
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (1223, "Uživatel zrušil potvrzení UAC");
        }
    }

    private static bool IsAdmin()
    {
        using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }
}

public static class NetworkInfo
{
    /// <summary>IPv4 adresa PC na domácí síti: privátní rozsah, rozhraní s bránou, ne virtuální adaptér.</summary>
    public static IPAddress? LanAddress()
    {
        var candidates = new List<(IPAddress Ip, int Score)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = nic.GetIPProperties();
            var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            var isVirtual = nic.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                || nic.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase)
                || nic.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase)
                || nic.Description.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase);
            foreach (var ua in props.UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork || !IsPrivate(ua.Address)) continue;
                var score = (hasGateway ? 10 : 0) + (isVirtual ? 0 : 5) + (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 1 : 0);
                candidates.Add((ua.Address, score));
            }
        }
        return candidates.OrderByDescending(c => c.Score).Select(c => c.Ip).FirstOrDefault();
    }

    /// <summary>10/8, 172.16/12, 192.168/16 a loopback.</summary>
    public static bool IsPrivate(IPAddress? ip)
    {
        if (ip is null) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168);
    }
}

internal static class Dwm
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;

    /// <summary>Tmavý titulek okna, barva pozadí aplikace (#08090B).</summary>
    public static void UseDarkTitleBar(IntPtr hwnd)
    {
        var on = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        var color = 0x000B0908; // COLORREF je 0x00BBGGRR
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref color, sizeof(int));
    }
}
