using MudBlazor.Services;
using Nameless.InfoPhoenix.Web.Components;
using Nameless.InfoPhoenix.Web.Infrastructure;
using Nameless.InfoPhoenix.Web.Theming;

namespace Nameless.InfoPhoenix.Web;

public sealed class Program {
    private Program() { }

    public static async Task Main(string[] args) {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddRazorComponents()
               .AddInteractiveServerComponents();

        builder.Services.AddMudServices();
        builder.Services.AddSingleton<AppPaths>();
        builder.Services.AddSingleton<UiPreferencesStore>();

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
