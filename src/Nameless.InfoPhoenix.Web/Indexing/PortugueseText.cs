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
    public static Analyzer CreateAnalyzer() => Analyzer.NewAnonymous((_, reader) => {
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
    });

    /// <summary>
    ///     The distinct terms of a text, as the analyzer writes them in the index.
    /// </summary>
    public static IReadOnlySet<string> GetTerms(Analyzer analyzer, string text) {
        using var stream = analyzer.GetTokenStream(DocumentIndex.TextField, text);
        var term = stream.AddAttribute<ICharTermAttribute>();
        var terms = new HashSet<string>();

        stream.Reset();

        while (stream.IncrementToken()) {
            terms.Add(term.ToString()!);
        }

        stream.End();

        return terms;
    }
}
