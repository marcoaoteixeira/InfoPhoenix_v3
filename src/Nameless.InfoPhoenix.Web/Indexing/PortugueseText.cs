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
    ///     The terms of a text in order, as the analyzer writes them in the index, with their positions from the first one.
    ///     Stop words are left out, but count in the positions.
    /// </summary>
    public static IReadOnlyList<(string Term, int Position)> GetTerms(Analyzer analyzer, string text) {
        using var stream = analyzer.GetTokenStream(DocumentIndex.TextField, text);
        var term = stream.AddAttribute<ICharTermAttribute>();
        var increment = stream.AddAttribute<IPositionIncrementAttribute>();
        var terms = new List<(string Term, int Position)>();
        var position = 0;

        stream.Reset();

        while (stream.IncrementToken()) {
            position = terms.Count == 0 ? 0 : position + increment.PositionIncrement;
            terms.Add((term.ToString()!, position));
        }

        stream.End();

        return terms;
    }

    private sealed class PortugueseAnalyzer : Analyzer {
        protected override TokenStreamComponents CreateComponents(string fieldName, TextReader reader) {
            var tokenizer = new StandardTokenizer(LuceneVersion.LUCENE_48, reader);
            TokenStream stream = new LowerCaseFilter(LuceneVersion.LUCENE_48, tokenizer);

            // Before the stop words, which are listed without accents.
            stream = new ASCIIFoldingFilter(stream);
            stream = new StopFilter(LuceneVersion.LUCENE_48, stream, BrazilianAnalyzer.DefaultStopSet);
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
