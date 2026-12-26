using System.Globalization;
using System.IO.Enumeration;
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
public sealed record SearchHit(Guid DocumentId, string FileName, float? Score, IReadOnlyList<SnippetPart> Snippet);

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

    // Only to sort by file name, as a person does: "Ágata" between "abacate" and "azul".
    private const string FileNameOrderField = "fileNameOrder";

    // The most a term can score in the text (BM25: k1 + 1), however often it is there.
    private const float FileNameScore = 2.2f;

    // A little more than a term can score, in the text and the file name together.
    private const float MaxTermScore = 5;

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
            new SortedDocValuesField(FileNameOrderField,
                                     new BytesRef(CultureInfo.InvariantCulture.CompareInfo.GetSortKey(fileName).KeyData))
        };

        // Searchable as a whole and word by word: the analyzer keeps "relatorio_2024" and "ata.txt" as one word.
        string[] names = [fileName, Path.GetFileNameWithoutExtension(fileName), fileName.Replace('_', ' ').Replace('.', ' ')];

        foreach (var name in names) {
            document.Add(new TextField(FileNameField, name, Field.Store.NO));
            document.Add(new TextField(WholeFileNameField, name, Field.Store.NO));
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
    ///     Removes every document.
    /// </summary>
    public void Clear() {
        _writer.Value.DeleteAll();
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
    ///     The documents that have any of the terms of a search, in their text or file name, and none of the excluded
    ///     ones, including changes not yet committed. Those with more of the terms come first, then by relevance. With
    ///     only excluded terms, all the others are given by file name, without a score.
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
        var query = new BooleanQuery(); // without terms it finds nothing

        foreach (var term in search.Terms.Select(term => term.Words)) {
            query.Add(CreateQuery(TextField, term), Occur.SHOULD);
            query.Add(new ConstantScoreQuery(CreateQuery(FileNameField, term)) { Boost = FileNameScore }, Occur.SHOULD);

            // For each term found, more than all the other terms can score: a document with more of them comes first.
            query.Add(new ConstantScoreQuery(Anywhere(term)) { Boost = MaxTermScore * (search.Terms.Count - 1) }, Occur.SHOULD);
        }

        foreach (var term in search.Excluded.Select(term => term.Words)) {
            query.Add(Anywhere(term), Occur.MUST_NOT);
        }

        var onlyExclusions = search.Terms.Count == 0 && search.Excluded.Count > 0;

        if (onlyExclusions) {
            query.Add(new MatchAllDocsQuery(), Occur.MUST);
        }

        var searcher = new IndexSearcher(reader) { Similarity = new WordSimilarity() };
        var hits = onlyExclusions
            ? searcher.Search(query, limit, new Sort(new SortField(FileNameOrderField, SortFieldType.STRING)))
            : searcher.Search(query, limit);

        return hits.ScoreDocs
                   .Select(hit => {
                       var document = searcher.Doc(hit.Doc);
                       var content = document.Get(TextField);
                       var matches = FindMatches(reader, hit.Doc, search, writer.Analyzer, content);

                       float? score = onlyExclusions ? null : hit.Score;

                       return new SearchHit(Guid.Parse(document.Get(DocumentIdField)), document.Get(FileNameField), score,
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

    // The words of a term together, in the text or the file name.
    private static Query CreateQuery(string field, Phrase term) {
        if (SearchQuery.HasWildcard(term)) {
            var wholeField = field == TextField ? WholeTextField : WholeFileNameField;

            // As spans, all the words found score together like one word, and have no limit in number.
            return new SpanNearQuery([.. term.Select(word => new SpanMultiTermQueryWrapper<WildcardQuery>(
                new WildcardQuery(new Term(wholeField, word.Term))))], term[^1].Position - term.Count + 1, inOrder: true);
        }

        var query = new PhraseQuery();

        foreach (var (word, position) in term) {
            query.Add(new Term(field, word), position);
        }

        return query;
    }

    // The documents with a term, in the text or the file name.
    private static BooleanQuery Anywhere(Phrase term) => new() {
        { CreateQuery(TextField, term), Occur.SHOULD },
        { CreateQuery(FileNameField, term), Occur.SHOULD }
    };

    // Where the terms are in the text of a document, in order and without overlaps. A term of several words is one match.
    private static List<(int Start, int End)> FindMatches(IndexReader reader, int document, SearchQuery search,
                                                          Analyzer analyzer, string text) {
        var found = new List<(int Start, int End)>();
        IReadOnlyList<(string Term, int Position, int Start, int End)>? wholeWords = null;

        foreach (var term in search.Terms.Select(term => term.Words)) {
            List<Dictionary<int, (int Start, int End)>> places;

            if (SearchQuery.HasWildcard(term)) {
                // The text is analyzed again: positions of whole words in the index would take more space, and one
                // lookup for each word found in each result.
                wholeWords ??= PortugueseText.GetTerms(analyzer, text, WholeTextField);
                places = term.Select(word => FindPlaces(wholeWords, word.Term)).ToList();
            } else {
                places = term.Select(word => FindPlaces(reader, document, word.Term)).ToList();
            }

            foreach (var (position, first) in places[0]) {
                if (term.Zip(places).All(word => word.Second.ContainsKey(position + word.First.Position))) {
                    found.Add((first.Start, places[^1][position + term[^1].Position].End));
                }
            }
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

    // Where the whole words that match a pattern are, by their position among the words.
    private static Dictionary<int, (int Start, int End)> FindPlaces(
        IEnumerable<(string Term, int Position, int Start, int End)> words, string pattern) {
        return words.Where(word => FileSystemName.MatchesSimpleExpression(pattern, word.Term, ignoreCase: false))
                    .ToDictionary(word => word.Position, word => (word.Start, word.End));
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

        // For the spans of %: by default, the weights of all the words found would add up, and each place would
        // count half.
        public override Explanation IdfExplain(CollectionStatistics collectionStats, TermStatistics[] termStats) => new(1, "");

        protected override float SloppyFreq(int distance) => 1;
    }
}
