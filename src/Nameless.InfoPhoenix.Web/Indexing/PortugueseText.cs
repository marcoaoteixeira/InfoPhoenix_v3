using System.Text.RegularExpressions;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Br;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Analysis.Miscellaneous;
using Lucene.Net.Analysis.Pattern;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Util;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Splits Portuguese text into stems without case and accents. Indexing and searching must use the same analyzer.
/// </summary>
internal static class PortugueseText {
    public static Analyzer CreateAnalyzer() => new PortugueseAnalyzer();

    /// <summary>
    ///     The terms of a text in order, as the analyzer writes them in the index for a field, with their positions from
    ///     the first one and where each is in the text. Stop words are left out, but count in the positions.
    /// </summary>
    public static IReadOnlyList<(string Term, int Position, int Start, int End)> GetTerms(Analyzer analyzer, string text,
                                                                                          string field) {
        using var stream = analyzer.GetTokenStream(field, text);
        var term = stream.AddAttribute<ICharTermAttribute>();
        var increment = stream.AddAttribute<IPositionIncrementAttribute>();
        var offset = stream.AddAttribute<IOffsetAttribute>();
        var terms = new List<(string Term, int Position, int Start, int End)>();
        var position = 0;

        stream.Reset();

        while (stream.IncrementToken()) {
            position = terms.Count == 0 ? 0 : position + increment.PositionIncrement;
            terms.Add((term.ToString()!, position, offset.StartOffset, offset.EndOffset));
        }

        stream.End();

        return terms;
    }

    // By default, the filters made for the first field would be used for all of them.
    private sealed class PortugueseAnalyzer() : Analyzer(PER_FIELD_REUSE_STRATEGY) {
        protected override TokenStreamComponents CreateComponents(string fieldName, TextReader reader) {
            var tokenizer = new StandardTokenizer(LuceneVersion.LUCENE_48, reader);
            TokenStream stream = new LowerCaseFilter(LuceneVersion.LUCENE_48, tokenizer);

            // Before the stop words, which are listed without accents.
            stream = new ASCIIFoldingFilter(stream);
            stream = new StopFilter(LuceneVersion.LUCENE_48, stream, BrazilianAnalyzer.DefaultStopSet);

            // A term with % is searched in whole words, not in stems.
            if (fieldName is DocumentIndex.WholeTextField or DocumentIndex.WholeFileNameField) {
                return new TokenStreamComponents(tokenizer, stream);
            }

            // Plurals the stemmer misses: coleções, imagens, and jornais or papéis (but not país or leis).
            stream = new PatternReplaceFilter(stream, new Regex("(oes|aos)$"), "ao", all: false);
            stream = new PatternReplaceFilter(stream, new Regex("ns$"), "m", all: false);
            stream = new PatternReplaceFilter(stream, new Regex("(?<=..[ae])is$"), "l", all: false);
            stream = new BrazilianStemFilter(stream);

            return new TokenStreamComponents(tokenizer, stream);
        }

        // So that a phrase does not cross two values of a field.
        public override int GetPositionIncrementGap(string fieldName) => 10;
    }
}
