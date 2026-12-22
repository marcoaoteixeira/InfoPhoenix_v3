using Serilog;
using Serilog.Events;

namespace InfoPhoenix.Poc;

internal static class LoggingSetup
{
    private const string FilePrefix = "infophoenix-";

    public static Serilog.ILogger CreateLogger()
    {
        Directory.CreateDirectory(AppInfo.LogDirectory);

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.File(
                path: Path.Combine(AppInfo.LogDirectory, FilePrefix + ".log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }

    /// <summary>Arquivo de log mais recente (o que está sendo escrito agora).</summary>
    public static string? GetCurrentLogFile()
    {
        if (!Directory.Exists(AppInfo.LogDirectory))
            return null;

        return new DirectoryInfo(AppInfo.LogDirectory)
            .EnumerateFiles(FilePrefix + "*.log")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault()
            ?.FullName;
    }
}
