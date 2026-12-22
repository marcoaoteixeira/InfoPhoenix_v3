using System.Reflection;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

/// <summary>
///     Static information about the running application.
/// </summary>
public static class AppInfo {
    /// <summary>
    ///     Application version (informational version without the source revision suffix, e.g. <c>1.0.0</c>).
    /// </summary>
    public static string Version { get; } = GetVersion(typeof(AppInfo).Assembly);

    internal static string GetVersion(Assembly assembly) {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        return string.IsNullOrWhiteSpace(informational)
            ? assembly.GetName().Version?.ToString(fieldCount: 3) ?? "0.0.0"
            : StripSourceRevision(informational);
    }

    /// <summary>
    ///     Removes SemVer build metadata (<c>+...</c>), which the SDK fills with the git commit hash.
    /// </summary>
    internal static string StripSourceRevision(string version) {
        var plus = version.IndexOf('+', StringComparison.Ordinal);

        return plus < 0 ? version : version[..plus];
    }
}
