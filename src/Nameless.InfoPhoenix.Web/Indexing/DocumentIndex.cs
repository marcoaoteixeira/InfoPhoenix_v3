using Lucene.Net.Analysis;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Search.Similarities;
using Lucene.Net.Search.Spans;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Nameless.InfoPhoenix.Web.Infrastructure;
using Phrase = System.Collections.Generic.IReadOnlyList<(string Term, int Position)>;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A document found by <see cref="DocumentIndex.Search" />.
/// </summary>
public sealed record SearchHit(Guid DocumentId, string FileName, float Score, IReadOnlyList<SnippetPart> Snippet);

/// <summary>
///     The search index of the application. It is opened at first use, and changes are written to disk on
///     <see cref="Commit" /> or <see cref="Dispose" />. Safe to use from several threads.
/// </summary>
public sealed class DocumentIndex(AppPaths paths) : IDisposable {
    internal const string DocumentIdField = "documentId";
    internal const string CollectionIdField = "collectionId";
    internal const string FileNameField = "fileName";
    internal const string TextField = "text";

    // The same as the two above, with whole words instead of stems.
    internal const string WholeFileNameField = "wholeFileName";
    internal const string WholeTextField = "wholeText";

    // The most a word can score in the text (BM25: k1 + 1), however often it is there.
    private const float FileNameScore = 2.2f;

    // The character positions of each word, to find the matches for a snippet without analyzing the text again.
    private static readonly FieldType TextWithPositions = new(Lucene.Net.Documents.TextField.TYPE_STORED) {
        IndexOptions = IndexOptions.DOCS_AND_FREQS_AND_POSITIONS_AND_OFFSETS
    };

    private readonly Lazy<IndexWriter> _writer = new(() => new IndexWriter(
        FSDirectory.Open(paths.IndexDirectory),
        new IndexWriterConfig(LuceneVersion.LUCENE_48, PortugueseText.CreateAnalyzer())));

    /// <summary>
    ///     Adds a document, or replaces the one with the same id.
    /// </summary>
    public void Save(Guid documentId, Guid collectionId, string fileName, string text) {
        var document = new Document {
            new StringField(DocumentIdField, documentId.ToString(), Field.Store.YES),
            new StringField(CollectionIdField, collectionId.ToString(), Field.Store.YES),
            new StoredField(FileNameField, fileName),
            new Field(TextField, text, TextWithPositions),
            new TextField(WholeTextField, text, Field.Store.NO),
            // The whole name is enough for *(): a part of the other forms is inside one of its words.
            new TextField(WholeFileNameField, fileName, Field.Store.NO)
        };

        // Searchable as a whole and word by word: the analyzer keeps "relatorio_2024" and "ata.txt" as one word.
        string[] names = [fileName, Path.GetFileNameWithoutExtension(fileName), fileName.Replace('_', ' ').Replace('.', ' ')];

        foreach (var name in names) {
            document.Add(new TextField(FileNameField, name, Field.Store.NO));
        }

        _writer.Value.UpdateDocument(new Term(DocumentIdField, documentId.ToString()), document);
    }

    /// <summary>
    ///     Removes a document. An unknown id is not an error.
    /// </summary>
    public void Remove(Guid documentId) {
        _writer.Value.DeleteDocuments(new Term(DocumentIdField, documentId.ToString()));
    }

    /// <summary>
    ///     Removes all documents of a collection. An unknown id is not an error.
    /// </summary>
    public void RemoveCollection(Guid collectionId) {
        _writer.Value.DeleteDocuments(new Term(CollectionIdField, collectionId.ToString()));
    }

    /// <summary>
    ///     Writes the pending changes to disk.
    /// </summary>
    public void Commit() {
        _writer.Value.Commit();
    }

    /// <summary>
    ///     Ids of the documents of a collection, including changes not yet committed.
    /// </summary>
    public IReadOnlySet<Guid> ListDocumentIds(Guid collectionId) {
        using var reader = DirectoryReader.Open(_writer.Value, applyAllDeletes: true);
        var searcher = new IndexSearcher(reader);
        var hits = searcher.Search(new TermQuery(new Term(CollectionIdField, collectionId.ToString())), int.MaxValue);
        var fields = new HashSet<string> { DocumentIdField };

        return hits.ScoreDocs
                   .Select(hit => Guid.Parse(searcher.Doc(hit.Doc, fields).Get(DocumentIdField)))
                   .ToHashSet();
    }

    /// <summary>
    ///     The documents that have all the words of a text, in their text or file name, by relevance, including changes
    ///     not yet committed. The parts of words in <c>*()</c> count together as one more word.
    ///     <see langword="null" /> when the index is empty.
    /// </summary>
    public IReadOnlyList<SearchHit>? Search(string text, int limit) {
        var writer = _writer.Value;
        using var reader = DirectoryReader.Open(writer, applyAllDeletes: true);

        if (reader.NumDocs == 0) {
            return null;
        }

        // Built from the terms, not by the parser of Lucene: no text can be invalid.
        var search = SearchQuery.Parse(writer.Analyzer, text);
        var words = new BooleanQuery(); // without words it finds nothing

        foreach (var word in search.Words) {
            words.Add(new BooleanQuery {
                { CreateQuery(TextField, word), Occur.SHOULD },
                { new ConstantScoreQuery(CreateQuery(FileNameField, word)) { Boost = FileNameScore }, Occur.SHOULD }
            }, Occur.MUST);
        }

        if (search.Parts.Count > 0) {
            words.Add(new BooleanQuery {
                { Containing(WholeTextField, search.Parts), Occur.SHOULD },
                { new ConstantScoreQuery(Containing(WholeFileNameField, search.Parts)) { Boost = FileNameScore }, Occur.SHOULD }
            }, Occur.MUST);
        }

        var query = new BooleanQuery { { words, Occur.MUST } };

        if (search.Excluded.Count > 0) {
            query.Add(AnyOf(search.Excluded), Occur.MUST_NOT);
        }

        var searcher = new IndexSearcher(reader) { Similarity = new WordSimilarity() };

        if (search.Emphasized.Count > 0) {
            // As much as the best document scores without it, so that the emphasized ones always come first.
            var best = searcher.Search(query, 1).MaxScore;
            query.Add(new ConstantScoreQuery(AnyOf(search.Emphasized)) { Boost = best }, Occur.SHOULD);
        }

        return searcher.Search(query, limit).ScoreDocs
                       .Select(hit => {
                           var document = searcher.Doc(hit.Doc);
                           var content = document.Get(TextField);
                           var matches = FindMatches(reader, hit.Doc, search, writer.Analyzer, content);

                           return new SearchHit(Guid.Parse(document.Get(DocumentIdField)), document.Get(FileNameField), hit.Score,
                                                Snippet.Create(content, matches));
                       })
                       .ToList();
    }

    /// <summary>
    ///     The whole text of a document, with the words of a search apart. <see langword="null" /> when the document is
    ///     not in the index.
    /// </summary>
    public IReadOnlyList<SnippetPart>? Read(Guid documentId, string searchText) {
        var writer = _writer.Value;
        using var reader = DirectoryReader.Open(writer, applyAllDeletes: true);
        var searcher = new IndexSearcher(reader);
        var hits = searcher.Search(new TermQuery(new Term(DocumentIdField, documentId.ToString())), 1).ScoreDocs;

        if (hits.Length == 0) {
            return null;
        }

        var text = searcher.Doc(hits[0].Doc).Get(TextField);
        var search = SearchQuery.Parse(writer.Analyzer, searchText);
        var matches = FindMatches(reader, hits[0].Doc, search, writer.Analyzer, text);

        return Snippet.Split(text, matches, 0, text.Length);
    }

    /// <summary>
    ///     Commits the pending changes and closes the index.
    /// </summary>
    public void Dispose() {
        if (!_writer.IsValueCreated) {
            return;
        }

        _writer.Value.Dispose();
        _writer.Value.Directory.Dispose();
    }

    private static PhraseQuery CreateQuery(string field, Phrase phrase) {
        var query = new PhraseQuery();

        foreach (var (term, position) in phrase) {
            query.Add(new Term(field, term), position);
        }

        return query;
    }

    // The words with one of the parts. As spans, they score together like one word, and have no limit in number.
    private static SpanOrQuery Containing(string field, IEnumerable<string> parts) {
        return new SpanOrQuery([.. parts.Select(part => new SpanMultiTermQueryWrapper<WildcardQuery>(
            new WildcardQuery(new Term(field, $"*{part}*"))))]);
    }

    // The documents with at least one of the phrases, in the text or the file name.
    private static BooleanQuery AnyOf(IEnumerable<Phrase> phrases) {
        var query = new BooleanQuery();

        foreach (var phrase in phrases) {
            query.Add(CreateQuery(TextField, phrase), Occur.SHOULD);
            query.Add(CreateQuery(FileNameField, phrase), Occur.SHOULD);
        }

        return query;
    }

    // Where the words, the emphasized terms and the words with a part are in the text of a document, in order and without
    // overlaps. A term of several words is one match.
    private static List<(int Start, int End)> FindMatches(IndexReader reader, int document, SearchQuery search,
                                                          Analyzer analyzer, string text) {
        var found = new List<(int Start, int End)>();

        foreach (var phrase in search.Words.Concat(search.Emphasized)) {
            var places = phrase.Select(word => FindPlaces(reader, document, word.Term)).ToList();

            foreach (var (position, first) in places[0]) {
                if (phrase.Zip(places).All(word => word.Second.ContainsKey(position + word.First.Position))) {
                    found.Add((first.Start, places[^1][position + phrase[^1].Position].End));
                }
            }
        }

        if (search.Parts.Count > 0) {
            found.AddRange(FindParts(analyzer, text, search.Parts));
        }

        found.Sort();
        var matches = new List<(int Start, int End)>();

        foreach (var match in found) {
            if (matches.Count > 0 && match.Start < matches[^1].End) {
                matches[^1] = (matches[^1].Start, Math.Max(matches[^1].End, match.End));
            } else {
                matches.Add(match);
            }
        }

        return matches;
    }

    // Where the words with one of the parts are. The text is analyzed again: positions of whole words in the index would
    // take more space, and one lookup for each word found in each result.
    private static List<(int Start, int End)> FindParts(Analyzer analyzer, string text, IReadOnlyList<string> parts) {
        using var stream = analyzer.GetTokenStream(WholeTextField, text);
        var term = stream.AddAttribute<ICharTermAttribute>();
        var offset = stream.AddAttribute<IOffsetAttribute>();
        var places = new List<(int Start, int End)>();

        stream.Reset();

        while (stream.IncrementToken()) {
            var word = term.ToString()!;

            if (parts.Any(part => word.Contains(part, StringComparison.Ordinal))) {
                places.Add((offset.StartOffset, offset.EndOffset));
            }
        }

        stream.End();

        return places;
    }

    // Where a term is in the text of a document, by its position among the words.
    private static Dictionary<int, (int Start, int End)> FindPlaces(IndexReader reader, int document, string term) {
        var places = new Dictionary<int, (int Start, int End)>();
        var positions = MultiFields.GetTermPositionsEnum(reader, liveDocs: null, TextField, new BytesRef(term));

        if (positions?.Advance(document) != document) {
            return places; // the term is only in the file name
        }

        for (var i = 0; i < positions.Freq; i++) {
            places.Add(positions.NextPosition(), (positions.StartOffset, positions.EndOffset));
        }

        return places;
    }

    // Every word weighs the same. By default, a word that most documents have scores almost nothing in the text.
    private sealed class WordSimilarity : BM25Similarity {
        protected override float Idf(long docFreq, long numDocs) => 1;

        // For the spans of *(): by default, the weights of all the words found would add up, and each place would
        // count half.
        public override Explanation IdfExplain(CollectionStatistics collectionStats, TermStatistics[] termStats) => new(1, "");

        protected override float SloppyFreq(int distance) => 1;
    }
}
