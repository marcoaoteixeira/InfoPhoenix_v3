using System.Text.RegularExpressions;
using Lucene.Net.Analysis;
using Phrase = System.Collections.Generic.IReadOnlyList<(string Term, int Position)>;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A term as typed, without its quotes and <c>-</c>, and its place in the text, with them. <see cref="Words" /> are
///     the ones to search for: none when the term does not count.
/// </summary>
internal sealed record SearchTerm(string Text, bool IsExpression, bool IsExcluded, int Start, int End) {
    public Phrase Words { get; init; } = [];
}

/// <summary>
///     A search as typed, read into terms to search for and to exclude. A term is a word, or an expression in quotes;
///     <c>-</c> excludes it and, outside quotes, <c>%</c> stands for any characters.
/// </summary>
internal sealed partial record SearchQuery(IReadOnlyList<SearchTerm> Terms, IReadOnlyList<SearchTerm> Excluded) {
    // A letter that the analyzer keeps inside a word and does not change, in the place of % while the text is analyzed.
    private const char WildcardLetter = '\u01C0';

    /// <summary>
    ///     Never fails: what is not part of the syntax is read as words. Terms without a searchable word, such as "de",
    ///     are left out, and repeated ones count once.
    /// </summary>
    public static SearchQuery Parse(Analyzer analyzer, string text) {
        var terms = ReadTerms(text)
                    .Select(term => term with {
                        Words = term.IsExpression ? Read(analyzer, term.Text, DocumentIndex.TextField) : ReadWord(analyzer, term.Text)
                    })
                    .Where(term => term.Words.Count > 0)
                    .DistinctBy(term => (term.IsExcluded, string.Join(' ', term.Words))) // the same words in the same places
                    .ToLookup(term => term.IsExcluded);

        return new SearchQuery([.. terms[false]], [.. terms[true]]);
    }

    /// <summary>
    ///     Every term as typed, also the ones that do not count.
    /// </summary>
    public static IReadOnlyList<SearchTerm> ReadTerms(string text) {
        return [.. Term().Matches(text).Select(match => {
            var word = match.Groups["word"];

            return new SearchTerm(word.Success ? LoneWildcard().Replace(word.Value, string.Empty) : match.Groups["expression"].Value,
                !word.Success, match.Groups["minus"].Success, match.Index, match.Index + match.Length);
        })];
    }

    /// <summary>
    ///     Whether a term has a <c>%</c>: its words are then whole words, with <c>*</c> in its place.
    /// </summary>
    public static bool HasWildcard(Phrase term) => term.Any(word => word.Term.Contains('*'));

    private static Phrase ReadWord(Analyzer analyzer, string word) {
        if (!word.Contains('%')) {
            return Read(analyzer, word, DocumentIndex.TextField);
        }

        return [.. Read(analyzer, word.Replace('%', WildcardLetter), DocumentIndex.WholeTextField)
                   .Select(part => (part.Term.Replace(WildcardLetter, '*'), part.Position))];
    }

    private static Phrase Read(Analyzer analyzer, string text, string field) {
        return [.. PortugueseText.GetTerms(analyzer, text, field).Select(word => (word.Term, word.Position))];
    }

    // An expression in quotes, or a word up to a space. Parentheses and ";" separate words too: the search once had +(a;b).
    // "-" excludes only at the start of the search or after a space.
    [GeneratedRegex("""(?<minus>(?<!\S)-)?(?:"(?<expression>[^"]*)"|(?<word>[^\s"();]+))""")]
    private static partial Regex Term();

    // Without a letter or digit next to it, % would find every word.
    [GeneratedRegex(@"(?<![\w%])%+(?![\w%])")]
    private static partial Regex LoneWildcard();
}
