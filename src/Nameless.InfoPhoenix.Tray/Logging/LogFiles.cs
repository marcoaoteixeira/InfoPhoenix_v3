using System.Globalization;
using Serilog;
using Serilog.Core;

namespace Nameless.InfoPhoenix.Tray.Logging;

/// <summary>
///     The daily log files of the Tray and the Web. Both write to the same folder, each with its own prefix.
/// </summary>
internal static class LogFiles {
    /// <summary>
    ///     Logs folder of the user; the Web writes there too.
    /// </summary>
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix", "logs");

    /// <summary>
    ///     Logger of the Tray: <c>tray-&lt;yyyyMMdd&gt;.log</c> in <paramref name="directory"/>.
    /// </summary>
    public static Logger CreateLogger(string directory) {
        return new LoggerConfiguration()
               .WriteTo.File(Path.Combine(directory, "tray-.log"),
                             outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}",
                             formatProvider: CultureInfo.InvariantCulture,
                             rollingInterval: RollingInterval.Day,
                             rollOnFileSizeLimit: true,
                             fileSizeLimitBytes: 10 * 1024 * 1024,
                             retainedFileCountLimit: 14)
               .CreateLogger();
    }

    /// <summary>
    ///     Full path of the newest file of <paramref name="prefix"/>, or <c>null</c> if there is none.
    /// </summary>
    public static string? FindLatest(string directory, string prefix) {
        // By name, not last write time: Windows may update the latter late while the file is open.
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, $"{prefix}*.log").Max(StringComparer.Ordinal)
            : null;
    }
}
