using System.Resources;

namespace Nameless.InfoPhoenix.App.Resources;

/// <summary>
///     User-visible texts from <c>Strings.resx</c> (pt-BR).
/// </summary>
internal static class Strings {
    private static readonly ResourceManager Manager = new(typeof(Strings));

    public static string TrayOpen => Manager.GetString("Tray_Open")!;

    public static string TrayOpenFailed => Manager.GetString("Tray_OpenFailed")!;

    public static string AppAlreadyRunning => Manager.GetString("App_AlreadyRunning")!;
}
