using System.IO;
using System.IO.Compression;

namespace DetectiveAILauncher.Services;

public static class ZipHelper
{
    /// <summary>
    /// Extract a single file (e.g. caddy.exe) from a zip to a target path.
    /// </summary>
    public static void ExtractSingleFile(string zipPath, string entryName, string targetFilePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetFilePath)!);
        using var archive = ZipFile.OpenRead(zipPath);
        var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e =>
            e.Name.Equals("caddy.exe", StringComparison.OrdinalIgnoreCase));
        if (entry == null)
            throw new InvalidOperationException($"Could not find {entryName} or caddy.exe in zip.");
        entry.ExtractToFile(targetFilePath, overwrite: true);
    }

    /// <summary>
    /// Extract entire zip to directory.
    /// </summary>
    public static void ExtractToDirectory(string zipPath, string extractDir)
    {
        Directory.CreateDirectory(extractDir);
        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
    }
}
