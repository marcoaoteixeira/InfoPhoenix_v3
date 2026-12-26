using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Data;
using Nameless.InfoPhoenix.Web.Indexing;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

/// <summary>
///     Control channel of the Tray. It must stay backward compatible: an older Tray may drive a newer Web.
/// </summary>
internal static class ControlApi {
    /// <summary>
    ///     Maps the control endpoints. They require the key the Tray passes to this process; without one,
    ///     every call is rejected.
    /// </summary>
    public static void MapControlApi(this WebApplication app) {
        // On the group, so that a new route cannot forget it.
        var control = app.MapGroup("/api/control").AddEndpointFilter(async (invocation, next) => {
            var context = invocation.HttpContext;
            var key = context.RequestServices.GetRequiredService<IConfiguration>()["INFOPHOENIX_CONTROL_KEY"];

            if (string.IsNullOrEmpty(key) || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()),
                    Encoding.UTF8.GetBytes($"Bearer {key}"))) {
                // With a body: an empty 401 would be re-executed as a page and end as 400.
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized);
            }

            return await next(invocation);
        });

        control.MapPost("/shutdown", (IHostApplicationLifetime lifetime) => {
            // The server finishes this request before it stops.
            lifetime.StopApplication();

            return Results.Accepted();
        });

        control.MapPost("/restore-files", RestoreFilesAsync);
    }

    // After a restore: the files that are missing, and a search index that is not of another database. It is not
    // canceled with the request: the Tray waits for the end of it.
    private static async Task<IResult> RestoreFilesAsync(
        IDbContextFactory<InfoPhoenixDbContext> dbFactory, CollectionStore collections, DocumentRecreation recreation,
        DocumentIndex index) {
        await using (var db = await dbFactory.CreateDbContextAsync()) {
            // The migration at the start ignores the ones it does not know.
            if ((await db.Database.GetAppliedMigrationsAsync()).Except(db.Database.GetMigrations()).Any()) {
                return Results.Problem(statusCode: StatusCodes.Status409Conflict);
            }
        }

        List<string> notRecreated = [];
        List<string> withoutCopy = [];

        foreach (var collection in await collections.ListAsync()) {
            var (isFailed, hasMissingCopy) = await recreation.CreateMissingAsync(collection);

            if (isFailed) {
                notRecreated.Add(collection.Name);
            }

            if (hasMissingCopy) {
                withoutCopy.Add(collection.Name);
            }
        }

        await collections.ClearLastIndexedAtAsync();
        // Last: any failure before this keeps the index of the database that comes back.
        index.Clear();
        index.Commit();

        return Results.Ok(new { notRecreated, withoutCopy });
    }
}
