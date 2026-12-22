using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using InfoPhoenix.Poc.Web;
using Serilog;

namespace InfoPhoenix.Poc.Tray;

/// <summary>
/// Contexto WinForms sem janela: só o ícone da bandeja e o menu.
/// Os handlers são async void (eventos de UI) e sempre capturam exceções.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly WebHostManager _host = new();
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _restartItem;
    private readonly ToolStripMenuItem _exitItem;
    private bool _exiting;

    public TrayApplicationContext(bool openBrowserOnStart)
    {
        _openItem = new ToolStripMenuItem("Abrir Aplicativo", null, (_, _) => OpenBrowser()) { Enabled = false };
        _openItem.Font = new Font(_openItem.Font, FontStyle.Bold);
        _restartItem = new ToolStripMenuItem("Reiniciar Aplicação", null, OnRestartClick) { Enabled = false };
        _exitItem = new ToolStripMenuItem("Fechar", null, OnExitClick);

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _openItem,
            new ToolStripSeparator(),
            new ToolStripMenuItem("Procurar Atualizações", null, (_, _) => Log.Information("Procurar Atualizações: ainda não implementado")),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Criar Backup de Dados", null, (_, _) => Log.Information("Criar Backup de Dados: ainda não implementado")),
            new ToolStripMenuItem("Visualizar Logs", null, (_, _) => OpenCurrentLog()),
            _restartItem,
            new ToolStripSeparator(),
            _exitItem,
        ]);

        _notifyIcon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = $"{AppInfo.Name} (iniciando...)",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenBrowser();
        };

        _ = StartHostAsync(openBrowserOnStart);
    }

    private async Task StartHostAsync(bool openBrowser)
    {
        try
        {
            await _host.StartAsync();
            OnHostRunning();
            if (openBrowser) OpenBrowser();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Falha ao iniciar o host web");
            _notifyIcon.Text = $"{AppInfo.Name} (erro)";
            _restartItem.Enabled = true;
            ShowBalloon("Falha ao iniciar. Veja os logs.", ToolTipIcon.Error);
        }
    }

    private async void OnRestartClick(object? sender, EventArgs e)
    {
        _restartItem.Enabled = false;
        _openItem.Enabled = false;
        _notifyIcon.Text = $"{AppInfo.Name} (reiniciando...)";
        try
        {
            await _host.RestartAsync();
            OnHostRunning();
            ShowBalloon("Aplicação reiniciada.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Falha ao reiniciar o host web");
            _notifyIcon.Text = $"{AppInfo.Name} (erro)";
            ShowBalloon("Falha ao reiniciar. Veja os logs.", ToolTipIcon.Error);
        }
        finally
        {
            _restartItem.Enabled = !_exiting;
        }
    }

    private async void OnExitClick(object? sender, EventArgs e)
    {
        if (_exiting) return;
        _exiting = true;
        _exitItem.Enabled = _restartItem.Enabled = _openItem.Enabled = false;
        _notifyIcon.Text = $"{AppInfo.Name} (encerrando...)";

        try
        {
            await _host.DisposeAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Erro ao parar o host web");
        }
        finally
        {
            ExitThread();
        }
    }

    private void OnHostRunning()
    {
        _openItem.Enabled = true;
        _restartItem.Enabled = true;
        _notifyIcon.Text = Truncate($"{AppInfo.Name} - {_host.Url}", 127);
    }

    private void OpenBrowser()
    {
        if (_host.Url is not { } url) return;
        ShellOpen(url.ToString());
    }

    private void OpenCurrentLog()
    {
        var file = LoggingSetup.GetCurrentLogFile();
        if (file is null)
        {
            ShowBalloon("Nenhum arquivo de log encontrado.", ToolTipIcon.Warning);
            return;
        }
        ShellOpen(file);
    }

    private void ShellOpen(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Não foi possível abrir {Target}", target);
            ShowBalloon($"Não foi possível abrir {target}", ToolTipIcon.Error);
        }
    }

    private void ShowBalloon(string text, ToolTipIcon icon) =>
        _notifyIcon.ShowBalloonTip(3000, AppInfo.Name, text, icon);

    private static Icon LoadIcon()
    {
        try
        {
            // Ícone provisório embutido (Assetspp.ico), no tamanho pequeno do sistema (16px @100%).
            using var stream = typeof(TrayApplicationContext).Assembly.GetManifestResourceStream("InfoPhoenix.Poc.app.ico");
            return stream is null ? SystemIcons.Application : new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Não foi possível carregar o ícone da bandeja");
            return SystemIcons.Application;
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    protected override void ExitThreadCore()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        base.ExitThreadCore();
    }
}
