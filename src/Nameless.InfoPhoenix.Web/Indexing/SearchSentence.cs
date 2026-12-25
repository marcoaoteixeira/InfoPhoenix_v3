using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;
using Nameless.InfoPhoenix.Web.Resources;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Says in plain words what a search finds.
/// </summary>
internal static partial class SearchSentence {
    /// <summary>
    ///     Empty when the search has nothing to search for or exclude.
    /// </summary>
    public static string Create(string text, IStringLocalizer<Strings> localizer) {
        using var analyzer = PortugueseText.CreateAnalyzer();
        var search = SearchQuery.Parse(analyzer, text);
        var with = new List<string>();
        var without = search.Excluded.Select(term => localizer["Sentence_Without", Describe(term)].Value).ToList();
        string? previous = null;

        foreach (var term in search.Terms) {
            // "com" and "palavras que contêm" are said once for terms of the same kind in a row.
            var (kind, parts) = Read(term);
            with.Add(kind == previous && parts.Length == 1
                ? localizer["Sentence_Term", parts]
                : localizer["Sentence_With", localizer[kind, parts].Value]);
            previous = kind;
        }

        if (with.Count == 0) {
            return without.Count == 0 ? string.Empty : localizer["Sentence_AllDocuments", Join(without, localizer["Sentence_And"])];
        }

        var found = Join(with, localizer["Sentence_Or"]);

        return localizer["Sentence_Documents", without.Count == 0 ? found : $"{found}, {Join(without, localizer["Sentence_And"])}"];

        string Describe(SearchTerm term) {
            var (kind, parts) = Read(term);

            return localizer[kind, parts];
        }
    }

    private static (string Kind, object[] Parts) Read(SearchTerm term) {
        if (!SearchQuery.HasWildcard(term.Words)) {
            return ("Sentence_Term", [term.Text]);
        }

        // As in the search, a comma or a dot at its ends is not part of it: "%alug%," finds the words that contain "alug".
        var text = EndPunctuation().Replace(term.Text, string.Empty);

        // Several words, such as "guarda-ch%", or more than one part: shown as typed.
        if (term.Words.Count > 1 || Wildcard().Match(text) is not { Success: true } match) {
            return ("Sentence_Pattern", [text]);
        }

        var (start, middle, end) = (match.Groups["start"].Value, match.Groups["middle"].Value, match.Groups["end"].Value);

        return (start, middle, end) switch {
            (_, not "", _) => ("Sentence_Contains", [middle]),
            (_, _, "") => ("Sentence_Starts", [start]),
            ("", _, _) => ("Sentence_Ends", [end]),
            _ => ("Sentence_StartsAndEnds", [start, end])
        };
    }

    private static string Join(List<string> items, string last) {
        return items.Count == 1 ? items[0] : $"{string.Join(", ", items[..^1])}{last}{items[^1]}";
    }

    [GeneratedRegex(@"^[^\w%]+|[^\w%]+$")]
    private static partial Regex EndPunctuation();

    [GeneratedRegex(@"^(?:%+(?<middle>\w+)%+|(?<start>\w*)%+(?<end>\w*))$")]
    private static partial Regex Wildcard();
}
