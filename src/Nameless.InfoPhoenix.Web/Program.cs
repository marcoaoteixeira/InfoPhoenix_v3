using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using MudBlazor.Translations;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Components;
using Nameless.InfoPhoenix.Web.Data;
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

        // Pooling=False releases the file as soon as a context is disposed (lets tests delete their temp folder).
        builder.Services.AddDbContextFactory<InfoPhoenixDbContext>((sp, options) =>
            options.UseSqlite(new SqliteConnectionStringBuilder {
                DataSource = sp.GetRequiredService<AppPaths>().DatabasePath,
                Pooling = false
            }.ToString()));

        builder.Services.AddSingleton<CollectionStore>();
        builder.Services.AddSingleton<CollectionService>();

        var app = builder.Build();

        // SQLite creates the file, not the folder. A migration failure crashes startup on purpose.
        Directory.CreateDirectory(app.Services.GetRequiredService<AppPaths>().DataDirectory);
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<InfoPhoenixDbContext>>().CreateDbContextAsync()) {
            await db.Database.MigrateAsync();
        }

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
