using System.Text.RegularExpressions;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A field of the advanced search: some of the terms of a search, without the syntax.
/// </summary>
internal sealed partial class SearchField {
    public static readonly SearchField Expression = new(
        term => term is { IsExpression: true, IsExcluded: false },
        // One expression needs no quotes. With quotes, there can be more.
        terms => terms.Count == 1 ? terms[0].Text : string.Join(' ', terms.Select(term => $"\"{term.Text}\"")),
        value => value.Split('"', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(HasText).Select(text => $"\"{text}\""));

    public static readonly SearchField Part = new(
        term => term is { IsExpression: false, IsExcluded: false } && PartTerm().IsMatch(term.Text),
        terms => string.Join(' ', terms.Select(term => term.Text.Trim('%'))),
        value => Word().Matches(value).Select(word => $"%{word.Value}%"));

    public static readonly SearchField Excluded = new(
        term => term.IsExcluded,
        terms => string.Join(' ', terms.Select(Write)),
        value => SearchQuery.ReadTerms(value).Where(term => HasText(term.Text)).Select(term => $"-{Write(term)}"));

    private readonly Func<SearchTerm, bool> _has;
    private readonly Func<IReadOnlyList<SearchTerm>, string> _show;
    private readonly Func<string, IEnumerable<string>> _read;

    private SearchField(Func<SearchTerm, bool> has, Func<IReadOnlyList<SearchTerm>, string> show, Func<string, IEnumerable<string>> read) {
        (_has, _show, _read) = (has, show, read);
    }

    /// <summary>
    ///     What the field shows for a search.
    /// </summary>
    public string Read(string search) => _show(Terms(search));

    /// <summary>
    ///     The search with the terms typed in the field in the place of the ones it had. The rest does not change.
    /// </summary>
    public string Write(string search, string value) {
        var old = Terms(search);
        var terms = _read(value).ToList();

        // After an open quote, the quotes of a new term would close it: all the terms of the field go to the start.
        var quoteOpen = search.Count(character => character == '"') % 2 == 1;
        var inPlace = quoteOpen ? 0 : Math.Min(old.Count, terms.Count);

        // From the last to the first, so that the places of the others stay right.
        for (var i = old.Count - 1; i >= 0; i--) {
            var (start, end) = (old[i].Start, old[i].End);
            var replacement = i < inPlace ? terms[i] : string.Empty;

            if (i >= inPlace) {
                // With one of the spaces around it. A space stays, or is put, between what was before and after it.
                if (end < search.Length && char.IsWhiteSpace(search[end]) && (start == 0 || char.IsWhiteSpace(search[start - 1]))) {
                    end++;
                } else if (end == search.Length && start > 0 && char.IsWhiteSpace(search[start - 1])) {
                    start--;
                } else if (start > 0 && end < search.Length && !char.IsWhiteSpace(search[start - 1]) && !char.IsWhiteSpace(search[end])) {
                    replacement = " ";
                }
            } else if (old[i].IsExpression && !replacement.EndsWith('"') && end < search.Length && !char.IsWhiteSpace(search[end])) {
                replacement += " "; // without the closing quote it would join the next word
            }

            search = search[..start] + replacement + search[end..];
        }

        var added = string.Join(' ', terms.Skip(inPlace));

        if (added.Length == 0 || search.Length == 0) {
            return search + added;
        }

        if (quoteOpen) {
            return $"{added} {search}";
        }

        return char.IsWhiteSpace(search[^1]) ? search + added : $"{search} {added}";
    }

    private List<SearchTerm> Terms(string search) => [.. SearchQuery.ReadTerms(search).Where(term => HasText(term.Text) && _has(term))];

    // Such as "" or a "-" alone: nothing for a field to show.
    private static bool HasText(string text) => text.Any(character => character != '-' && !char.IsWhiteSpace(character));

    private static string Write(SearchTerm term) => term.IsExpression ? $"\"{term.Text}\"" : term.Text;

    [GeneratedRegex(@"^%+\w+%+$")]
    private static partial Regex PartTerm();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();
}
