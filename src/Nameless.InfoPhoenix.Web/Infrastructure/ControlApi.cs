using System.Security.Cryptography;
using System.Text;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

/// <summary>
///     Control channel of the tray App. It must stay backward compatible: an older App may drive a newer Web.
/// </summary>
internal static class ControlApi {
    /// <summary>
    ///     Maps the control endpoints. They require the key the App passes to this process; without one,
    ///     every call is rejected.
    /// </summary>
    public static void MapControlApi(this WebApplication app) {
        app.MapPost("/api/control/shutdown", (HttpContext context, IConfiguration configuration, IHostApplicationLifetime lifetime) => {
            var key = configuration["INFOPHOENIX_CONTROL_KEY"];

            if (string.IsNullOrEmpty(key) || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()),
                    Encoding.UTF8.GetBytes($"Bearer {key}"))) {
                // With a body: an empty 401 would be re-executed as a page and end as 400.
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized);
            }

            // The server finishes this request before it stops.
            lifetime.StopApplication();

            return Results.Accepted();
        });
    }
}
