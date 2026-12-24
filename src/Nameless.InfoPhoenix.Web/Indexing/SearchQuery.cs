using System.Text.RegularExpressions;
using Lucene.Net.Analysis;
using Phrase = System.Collections.Generic.IReadOnlyList<(string Term, int Position)>;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A search as typed, read into terms: the words outside parentheses, <c>+(a;b)</c> and <c>-(a;b)</c>, and the parts
///     of words of <c>*(a;b)</c>.
/// </summary>
internal sealed partial record SearchQuery(IReadOnlyList<Phrase> Words, IReadOnlyList<Phrase> Emphasized, IReadOnlyList<Phrase> Excluded,
                                           IReadOnlyList<string> Parts) {
    /// <summary>
    ///     Never fails: what is not a pattern is read as words. Terms without a searchable word, such as "de", are left out.
    /// </summary>
    public static SearchQuery Parse(Analyzer analyzer, string text) {
        var emphasized = new List<Phrase>();
        var excluded = new List<Phrase>();
        var parts = new List<string>();

        var words = Pattern().Replace(text, match => {
            if (match.Groups["sign"].Value == "*") {
                // Each word is a part, whether ";" or a space separates them.
                parts.AddRange(PortugueseText.GetTerms(analyzer, match.Groups["terms"].Value, DocumentIndex.WholeTextField)
                                             .Select(word => word.Term));

                return " ";
            }

            var phrases = match.Groups["sign"].Value == "+" ? emphasized : excluded;
            phrases.AddRange(match.Groups["terms"].Value.Split(';')
                                  .Select(term => PortugueseText.GetTerms(analyzer, term))
                                  .Where(phrase => phrase.Count > 0));

            return " ";
        });

        return new SearchQuery(
            [.. PortugueseText.GetTerms(analyzer, words).DistinctBy(word => word.Term).Select(word => new[] { word with { Position = 0 } })],
            emphasized, excluded, [.. parts.Distinct()]);
    }

    [GeneratedRegex(@"(?<sign>[+*-])\((?<terms>[^()]*)\)")]
    private static partial Regex Pattern();
}
