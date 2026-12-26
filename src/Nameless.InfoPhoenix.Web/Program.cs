using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazor;
using MudBlazor.Services;
using MudBlazor.Translations;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Components;
using Nameless.InfoPhoenix.Web.Data;
using Nameless.InfoPhoenix.Web.Documents;
using Nameless.InfoPhoenix.Web.Indexing;
using Nameless.InfoPhoenix.Web.Infrastructure;
using Nameless.InfoPhoenix.Web.Theming;
using Serilog;
using Serilog.Extensions.Logging;

namespace Nameless.InfoPhoenix.Web;

public sealed class Program {
    private Program() { }

    public static async Task Main(string[] args) {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddRazorComponents()
               .AddInteractiveServerComponents();

        // At the bottom in the middle: at the top it covers the buttons of a page for some seconds.
        builder.Services.AddMudServices(options => options.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomCenter);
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
        builder.Services.AddSingleton<IDocumentReader, TxtDocumentReader>();
        builder.Services.AddSingleton<IDocumentReader, PdfDocumentReader>();
        builder.Services.AddSingleton<IDocumentReader, DocxDocumentReader>();
        builder.Services.AddSingleton<IDocumentReader, XpsDocumentReader>();
        builder.Services.AddSingleton<WordApplication>();
        builder.Services.AddSingleton<IDocumentReader>(sp => new WordDocumentReader(".doc", sp.GetRequiredService<WordApplication>()));
        builder.Services.AddSingleton<IDocumentReader>(sp => new WordDocumentReader(".rtf", sp.GetRequiredService<WordApplication>()));
        builder.Services.AddSingleton<DocumentReaders>();

        // One more provider next to the default ones. The Tray relies on the folder and the "web-" prefix.
        builder.Services.AddSingleton<ILoggerProvider>(sp => new SerilogLoggerProvider(
            new LoggerConfiguration()
                .MinimumLevel.Verbose() // Logging:LogLevel decides what is logged
                .WriteTo.File(Path.Combine(sp.GetRequiredService<AppPaths>().LogsDirectory, "web-.log"),
                              outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
                              formatProvider: CultureInfo.InvariantCulture,
                              rollingInterval: RollingInterval.Day,
                              rollOnFileSizeLimit: true,
                              fileSizeLimitBytes: 10 * 1024 * 1024,
                              retainedFileCountLimit: 14)
                .CreateLogger(), dispose: true));

        // Pooling=False releases the file as soon as a context is disposed (lets tests delete their temp folder).
        builder.Services.AddDbContextFactory<InfoPhoenixDbContext>((sp, options) =>
            options.UseSqlite(new SqliteConnectionStringBuilder {
                DataSource = sp.GetRequiredService<AppPaths>().DatabasePath,
                Pooling = false
            }.ToString()));

        builder.Services.AddSingleton<CollectionStore>();
        builder.Services.AddSingleton<CollectionService>();
        builder.Services.AddSingleton<DocumentIndex>();
        builder.Services.AddSingleton<DocumentStore>();
        builder.Services.AddSingleton<SearchService>();
        builder.Services.AddSingleton<RecycleBin>();
        builder.Services.AddSingleton<DocumentRecreation>();
        builder.Services.AddSingleton<IndexingService>();
        // Stops a run before the index closes.
        builder.Services.AddHostedService(sp => sp.GetRequiredService<IndexingService>());

        var app = builder.Build();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            app.Logger.LogCritical(e.ExceptionObject as Exception, "The Web crashed.");

        // SQLite creates the file, not the folder. A migration failure crashes startup on purpose.
        Directory.CreateDirectory(app.Services.GetRequiredService<AppPaths>().DataDirectory);
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<InfoPhoenixDbContext>>().CreateDbContextAsync()) {
            // A Web killed while migrating leaves EF Core's lock behind, and every later start would wait for it forever.
            // Safe if another Web is migrating: SQLite makes this wait for its transaction.
            // A migration that rebuilds a table needs more: see docs/plans/22-migration-lock-recovery.md (Risks).
            if (File.Exists(app.Services.GetRequiredService<AppPaths>().DatabasePath)) {
                await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"");
            }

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
        app.MapControlApi();

        // Contract with the Tray, which reads this line from stdout.
        app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine($"INFOPHOENIX_URL={app.Urls.FirstOrDefault()}"));

        await app.RunAsync();
    }
}
