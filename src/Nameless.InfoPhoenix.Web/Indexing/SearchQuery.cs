using System.Text.RegularExpressions;
using Lucene.Net.Analysis;
using Phrase = System.Collections.Generic.IReadOnlyList<(string Term, int Position)>;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A search as typed, read into terms: the words outside parentheses and <c>-(a;b)</c>.
/// </summary>
internal sealed partial record SearchQuery(IReadOnlyList<Phrase> Words, IReadOnlyList<Phrase> Excluded) {
    /// <summary>
    ///     Never fails: what is not a pattern is read as words. Terms without a searchable word, such as "de", are left out.
    /// </summary>
    public static SearchQuery Parse(Analyzer analyzer, string text) {
        var excluded = new List<Phrase>();

        var words = Pattern().Replace(text, match => {
            excluded.AddRange(match.Groups["terms"].Value.Split(';')
                                   .Select(term => PortugueseText.GetTerms(analyzer, term))
                                   .Where(phrase => phrase.Count > 0));

            return " ";
        });

        return new SearchQuery(
            [.. PortugueseText.GetTerms(analyzer, words).DistinctBy(word => word.Term).Select(word => new[] { word with { Position = 0 } })],
            excluded);
    }

    [GeneratedRegex(@"-\((?<terms>[^()]*)\)")]
    private static partial Regex Pattern();
}
