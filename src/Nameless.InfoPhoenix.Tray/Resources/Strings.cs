using System.Resources;

namespace Nameless.InfoPhoenix.Tray.Resources;

/// <summary>
///     User-visible texts from <c>Strings.resx</c> (pt-BR).
/// </summary>
internal static class Strings {
    private static readonly ResourceManager Manager = new(typeof(Strings));

    public static string TrayOpen => Manager.GetString("Tray_Open")!;

    public static string TrayOpenFailed => Manager.GetString("Tray_OpenFailed")!;

    public static string TrayClose => Manager.GetString("Tray_Close")!;

    public static string TrayViewLogs => Manager.GetString("Tray_ViewLogs")!;

    public static string TrayViewLogsWeb => Manager.GetString("Tray_ViewLogsWeb")!;

    public static string TrayViewLogsTray => Manager.GetString("Tray_ViewLogsTray")!;

    public static string TrayLogNotFound => Manager.GetString("Tray_LogNotFound")!;

    public static string TrayLogOpenFailed => Manager.GetString("Tray_LogOpenFailed")!;

    public static string AppAlreadyRunning => Manager.GetString("App_AlreadyRunning")!;
}
