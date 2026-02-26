using System.IO;

namespace DetectiveAILauncher.Services;

public class CertExportService
{
    private readonly AppSettings _settings;

    public CertExportService(AppSettings settings)
    {
        _settings = settings;
    }

    public string RootCaPath => Path.Combine(_settings.CaddyDataDir, "pki", "authorities", "local", "root.crt");

    /// <summary>
    /// Folder containing root.crt (for "Open Cert Folder").
    /// </summary>
    public string CertFolderPath => Path.Combine(_settings.CaddyDataDir, "pki", "authorities", "local");

    public bool RootCaExists()
    {
        var path = RootCaPath;
        return File.Exists(path);
    }

    /// <summary>
    /// Copy root.crt to a user-chosen path. Returns path if successful.
    /// </summary>
    public string? ExportRootCaToFolder(string destinationFolder)
    {
        if (!RootCaExists()) return null;
        var dest = Path.Combine(destinationFolder, "caddy-internal-root.crt");
        try
        {
            File.Copy(RootCaPath, dest, overwrite: true);
            return dest;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Message to show when root.crt is missing (e.g. Caddy not started yet).
    /// </summary>
    public static string GetMessageWhenRootCaMissing()
    {
        return "Root CA not found. Start Caddy at least once to generate it (Caddy creates the cert on first run). " +
               "Use Start All or Start Caddy, then export the certificate.";
    }

    public static string GetCertTrustInstructions()
    {
        return """
            1. On the other PC, open https://<LAN_IP>/cert/root.crt in a browser (accept the certificate warning once to download).
               Or copy the exported root.crt to the other PC (Export Caddy Root CA above).
            2. On that PC, press Win+R, type: certlm.msc and press Enter.
            3. Expand "Trusted Root Certification Authorities" → right-click "Certificates" → All Tasks → Import.
            4. Select the root.crt file and complete the wizard.
            5. Restart the browser. Then open https://<LAN_IP>/ — the certificate should be trusted.

            Until the certificate is trusted on other PCs, browsers will show a certificate warning (expected for internal Caddy TLS).
            """;
    }
}
