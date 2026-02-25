using System.Diagnostics;

namespace DetectiveAILauncher.Services;

public static class FirewallHelper
{
    /// <summary>
    /// Add inbound rule for TCP port (e.g. 443 for Caddy). Requires admin.
    /// </summary>
    public static (bool success, string message) AddInboundTcpRule(string ruleName, int port)
    {
        try
        {
            var args = $"advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port}";
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = args,
                UseShellExecute = true,
                Verb = "runas",
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(10000);
            if (p != null && p.ExitCode == 0)
                return (true, "Rule added.");
            return (false, "netsh may require administrator. Add rule manually: see instructions.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string GetManualFirewallInstructions(int port)
    {
        return $"""
            To allow HTTPS from other PCs:
            1. Open Windows Defender Firewall with Advanced Security (wf.msc).
            2. Inbound Rules → New Rule → Port → TCP, Specific local ports: {port}.
            3. Allow the connection. Apply to Domain, Private, Public as needed.
            4. Name the rule e.g. "Detective AI Launcher HTTPS".
            """;
    }
}
