using System.Net;
using System.Text.RegularExpressions;
using InfoPhoenix.Poc.Web;

namespace InfoPhoenix.Poc.Tests;

/// <summary>
/// Sobe o host web de verdade (Kestrel em 127.0.0.1) e exercita o ciclo usado pelo menu da bandeja:
/// iniciar, "Reiniciar Aplicação" (StopAsync + DisposeAsync + novo WebApplication) e "Fechar".
/// </summary>
public sealed partial class WebHostManagerTests
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    [Fact]
    public async Task Restart_recria_o_host_na_mesma_porta_com_nova_instancia()
    {
        await using var host = new WebHostManager();

        await host.StartAsync();
        var firstUrl = host.Url!;
        var firstInstance = await GetInstanceIdAsync(firstUrl);

        await host.RestartAsync();
        var secondUrl = host.Url!;
        var secondInstance = await GetInstanceIdAsync(secondUrl);

        Assert.Equal(firstUrl, secondUrl);              // abas abertas conseguem reconectar
        Assert.NotEqual(firstInstance, secondInstance); // WebApplication (e o container de DI) foi recriado
        Assert.True(host.IsRunning);
    }

    [Fact]
    public async Task Restart_varias_vezes_seguidas_continua_respondendo()
    {
        await using var host = new WebHostManager();
        await host.StartAsync();

        var ids = new HashSet<string> { await GetInstanceIdAsync(host.Url!) };
        for (var i = 0; i < 3; i++)
        {
            await host.RestartAsync();
            ids.Add(await GetInstanceIdAsync(host.Url!));
        }

        Assert.Equal(4, ids.Count);
    }

    [Fact]
    public async Task Stop_libera_a_porta()
    {
        var host = new WebHostManager();
        await host.StartAsync();
        var url = host.Url!;

        await host.DisposeAsync();

        Assert.False(host.IsRunning);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => Http.GetAsync(url));
    }

    [Fact]
    public async Task Escuta_somente_em_loopback()
    {
        await using var host = new WebHostManager();
        await host.StartAsync();

        Assert.Equal(IPAddress.Loopback.ToString(), host.Url!.Host);
        var response = await Http.GetAsync(new Uri(host.Url, "counter"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<string> GetInstanceIdAsync(Uri url)
    {
        var html = await Http.GetStringAsync(url);
        var match = InstanceIdRegex().Match(html);
        Assert.True(match.Success, "Id da instância não encontrado na página inicial.");
        return match.Groups[1].Value;
    }

    [GeneratedRegex(@"Instância do host</th><td><code>([0-9a-f\-]{36})</code>")]
    private static partial Regex InstanceIdRegex();
}
