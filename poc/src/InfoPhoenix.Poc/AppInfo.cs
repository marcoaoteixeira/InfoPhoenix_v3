using System.Reflection;

namespace InfoPhoenix.Poc;

internal static class AppInfo
{
    public const string Name = "InfoPhoenix";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.0.0";

    /// <summary>Pasta de dados do usuário (logs etc.). Fora da pasta de extração do single-file.</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
}
