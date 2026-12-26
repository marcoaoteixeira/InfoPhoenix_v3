using Microsoft.Extensions.Localization;
using MudBlazor;
using Nameless.InfoPhoenix.Web.Indexing;
using Nameless.InfoPhoenix.Web.Resources;

namespace Nameless.InfoPhoenix.Web.Components.Pages;

/// <summary>
///     The message about a finished run (a C# class, not Razor code, so that it can be tested).
/// </summary>
internal static class IndexingMessage {
    public static Severity GetSeverity(IndexingResult result) {
        return result switch {
            { Error: not null } or { Recreation.Error: not null } => Severity.Error,
            { Failed: > 0 } => Severity.Warning,
            { Cancelled: true } => Severity.Info,
            _ => Severity.Success
        };
    }

    public static string Format(IndexingResult result, IStringLocalizer<Strings> localizer) {
        if (result.Error is { } error) {
            return localizer[$"Collections_Index_Error_{error}"];
        }

        if (result.Recreation is { } recreation) {
            return recreation.Error is { } problem
                ? localizer[$"Collections_Recreate_Error_{problem}", recreation.FileName ?? string.Empty]
                : localizer[$"Collections_Recreate_Done_{(recreation.Recreated == 1 ? "One" : "Many")}", recreation.Recreated];
        }

        // Nothing for zero.
        string? Count(string key, int count) {
            return count == 0 ? null : localizer[$"Collections_Index_{key}_{(count == 1 ? "One" : "Many")}", count].Value;
        }

        var title = localizer[result.Cancelled ? "Collections_Index_Cancelled" : "Collections_Index_Done"].Value;
        var counts = string.Join(", ", new[] {
            Count("Indexed", result.Indexed), Count("Removed", result.Removed), Count("Skipped", result.Skipped)
        }.OfType<string>());

        var isEmptyFolder = !result.Cancelled
                            && result is { Indexed: 0, Removed: 0, Skipped: 0, Failed: 0, Unsupported: 0 };

        string?[] sentences = [
            counts.Length == 0 ? $"{title}." : $"{title}: {counts}.",
            isEmptyFolder ? localizer["Collections_Index_EmptyFolder"].Value : null,
            Count("Failed", result.Failed),
            Count("Unsupported", result.Unsupported),
            result.Cancelled ? localizer["Collections_Index_CancelledHint"].Value : null
        ];

        return string.Join(" ", sentences.OfType<string>());
    }
}