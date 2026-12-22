using MudBlazor.Services;
using Nameless.InfoPhoenix.Web.Components;

namespace Nameless.InfoPhoenix.Web;

public sealed class Program {
    private Program() { }

    public static async Task Main(string[] args) {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddRazorComponents()
               .AddInteractiveServerComponents();

        builder.Services.AddMudServices();

        var app = builder.Build();

        if (!app.Environment.IsDevelopment()) {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }

        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapRazorComponents<App>()
           .AddInteractiveServerRenderMode();

        await app.RunAsync();
    }
}
