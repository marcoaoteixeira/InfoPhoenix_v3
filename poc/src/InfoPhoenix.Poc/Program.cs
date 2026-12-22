using System.Windows.Forms;
using InfoPhoenix.Poc.Tray;
using Serilog;

namespace InfoPhoenix.Poc;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\InfoPhoenix.Poc.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("O InfoPhoenix já está em execução (veja o ícone na bandeja).",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }

        Log.Logger = LoggingSetup.CreateLogger();

        try
        {
            Log.Information("Iniciando {App} {Version} (PID {Pid}). BaseDirectory: {BaseDir}",
                AppInfo.Name, AppInfo.Version, Environment.ProcessId, AppContext.BaseDirectory);

            Application.ThreadException += (_, e) => Log.Error(e.Exception, "Exceção não tratada na thread de UI");
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                Log.Fatal(e.ExceptionObject as Exception, "Exceção não tratada");

            ApplicationConfiguration.Initialize();
            // --no-browser: não abre o navegador na inicialização (útil para testes/autostart).
            var openBrowserOnStart = !args.Contains("--no-browser", StringComparer.OrdinalIgnoreCase);
            Application.Run(new TrayApplicationContext(openBrowserOnStart));

            Log.Information("Aplicação encerrada normalmente");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Falha fatal na aplicação");
            return 2;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
