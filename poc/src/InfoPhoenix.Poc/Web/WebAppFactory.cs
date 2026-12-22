using InfoPhoenix.Poc.Components;
using Serilog;

namespace InfoPhoenix.Poc.Web;

/// <summary>Monta o Blazor Web App (interatividade Server) escutando só em 127.0.0.1.</summary>
internal static class WebAppFactory
{
    public static WebApplication Create(int port)
    {
        // Num single-file com IncludeAllContentForSelfExtract, AppContext.BaseDirectory é a pasta
        // de extração, onde estão wwwroot\ e o *.staticwebassets.endpoints.json.
        // Fixar o content root evita depender do diretório atual (atalho, autostart etc.).
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = "wwwroot",
            ApplicationName = typeof(WebAppFactory).Assembly.GetName().Name,
        });

        // Usa o Log.Logger estático sem descartá-lo: sobrevive aos "Reiniciar Aplicação".
        builder.Services.AddSerilog();

        builder.WebHost.ConfigureKestrel(k => k.ListenLocalhostLoopbackOnly(port));

        builder.Services.AddSingleton<HostInstanceInfo>();
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();

        var app = builder.Build();

        if (!app.Environment.IsDevelopment())
            app.UseExceptionHandler("/Error", createScopeForErrors: true);

        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        return app;
    }

    private static void ListenLocalhostLoopbackOnly(this Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions options, int port)
        => options.Listen(System.Net.IPAddress.Loopback, port);
}

/// <summary>Identifica a instância atual do host web (muda a cada "Reiniciar Aplicação").</summary>
public sealed class HostInstanceInfo
{
    public Guid InstanceId { get; } = Guid.NewGuid();
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
}
