using System.Reflection;

namespace DetectiveAILauncher;

/// <summary>
/// Single source for app version (from assembly). Used in window title, About, and diagnostics.
/// </summary>
public static class AppVersion
{
    public static string Version =>
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0].Trim()
        ?? typeof(AppVersion).Assembly.GetName().Version?.ToString(3)
        ?? "1.0.0";

    public static string DisplayName => "Detective AI Launcher";
}
