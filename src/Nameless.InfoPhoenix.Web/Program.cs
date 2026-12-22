using System.Globalization;
using Microsoft.AspNetCore.Localization;
using MudBlazor.Services;
using MudBlazor.Translations;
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
        builder.Services.AddMudTranslations();

        // The UI is pt-BR only: every request (and Blazor circuit) runs as pt-BR whatever the browser asks for.
        builder.Services.AddLocalization();
        builder.Services.Configure<RequestLocalizationOptions>(options => {
            var culture = new CultureInfo("pt-BR");

            options.DefaultRequestCulture = new RequestCulture(culture);
            options.SupportedCultures = [culture];
            options.SupportedUICultures = [culture];
        });
        builder.Services.AddSingleton<AppPaths>();
        builder.Services.AddSingleton<UiPreferencesStore>();

        var app = builder.Build();

        if (!app.Environment.IsDevelopment()) {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }

        app.UseRequestLocalization();
        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapRazorComponents<App>()
           .AddInteractiveServerRenderMode();

        // Contract with the tray App, which reads this line from stdout.
        app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine($"INFOPHOENIX_URL={app.Urls.FirstOrDefault()}"));

        await app.RunAsync();
    }
}
