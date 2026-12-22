using System.Net;
using System.Net.Sockets;
using Serilog;

namespace InfoPhoenix.Poc.Web;

/// <summary>
/// Controla o ciclo de vida do WebApplication hospedado no processo da bandeja.
/// Reiniciar = StopAsync + DisposeAsync + criar outro WebApplication (mesma porta, se possível,
/// para que abas abertas consigam reconectar o circuito).
/// </summary>
internal sealed class WebHostManager : IAsyncDisposable
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);
    private const int MaxStartAttempts = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;
    private int _port;

    public Uri? Url { get; private set; }

    public bool IsRunning => _app is not null;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await StartCoreAsync(cancellationToken).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { await StopCoreAsync().ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Log.Information("Reiniciando host web");
            await StopCoreAsync().ConfigureAwait(false);
            await StartCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private async Task StartCoreAsync(CancellationToken cancellationToken)
    {
        if (_app is not null)
            return;

        for (var attempt = 1; ; attempt++)
        {
            if (_port == 0 || attempt > 1)
                _port = GetFreeLoopbackPort();

            var app = WebAppFactory.Create(_port);
            try
            {
                await app.StartAsync(cancellationToken).ConfigureAwait(false);
                _app = app;
                Url = new Uri($"http://127.0.0.1:{_port}/");
                Log.Information("Host web ouvindo em {Url}", Url);
                return;
            }
            catch (IOException ex) when (attempt < MaxStartAttempts)
            {
                // Porta tomada entre a sondagem e o bind (corrida rara): tenta outra.
                Log.Warning(ex, "Porta {Port} indisponível, tentando outra (tentativa {Attempt})", _port, attempt);
                await app.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                await app.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
    }

    private async Task StopCoreAsync()
    {
        var app = _app;
        if (app is null)
            return;

        _app = null;
        Url = null;

        using var cts = new CancellationTokenSource(StopTimeout);
        try
        {
            await app.StopAsync(cts.Token).ConfigureAwait(false);
        }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
            Log.Information("Host web parado");
        }
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}
