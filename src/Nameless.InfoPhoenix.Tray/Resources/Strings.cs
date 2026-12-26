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

    public static string TrayBackup => Manager.GetString("Tray_Backup")!;

    public static string BackupChooseFolder => Manager.GetString("Backup_ChooseFolder")!;

    public static string BackupInProgress => Manager.GetString("Backup_InProgress")!;

    public static string BackupInProgressIcon => Manager.GetString("Backup_InProgressIcon")!;

    public static string BackupSucceeded => Manager.GetString("Backup_Succeeded")!;

    public static string BackupFailed => Manager.GetString("Backup_Failed")!;

    public static string BackupNothingToBackUp => Manager.GetString("Backup_NothingToBackUp")!;

    public static string BackupPagesReopen => Manager.GetString("Backup_PagesReopen")!;

    public static string BackupWebNotRestarted => Manager.GetString("Backup_WebNotRestarted")!;
}
