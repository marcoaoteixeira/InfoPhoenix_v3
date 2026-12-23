namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A piece of a snippet, exactly as written in the document.
/// </summary>
public sealed record SnippetPart(string Text, bool IsMatch);

/// <summary>
///     A document found by <see cref="DocumentIndex.Search" />.
/// </summary>
public sealed record SearchHit(Guid DocumentId, string FileName, IReadOnlyList<SnippetPart> Snippet);

/// <summary>
///     Cuts the part of a text around its first match.
/// </summary>
internal static class Snippet {
    private const int Length = 240;
    private const int LengthBeforeMatch = 60;

    private static readonly char[] Spaces =
        [.. Enumerable.Range(0, char.MaxValue).Select(code => (char)code).Where(char.IsWhiteSpace)];

    /// <summary>
    ///     <paramref name="matches" /> are the positions of the words found, in order. Without any, gives the beginning
    ///     of the text.
    /// </summary>
    public static IReadOnlyList<SnippetPart> Create(string text, IReadOnlyList<(int Start, int End)> matches) {
        var (firstStart, firstEnd) = matches.Count > 0 ? matches[0] : (0, 0);
        var start = 0;

        // Both ends are moved to a space, so that no word is cut.
        if (firstStart > LengthBeforeMatch) {
            var space = text.IndexOfAny(Spaces, firstStart - LengthBeforeMatch, LengthBeforeMatch);
            start = space < 0 ? firstStart : space + 1;
        }

        var end = Math.Min(start + Length, text.Length);

        if (end < text.Length) {
            var space = text.LastIndexOfAny(Spaces, end, end - start);
            end = Math.Max(space < 0 ? end : space, firstEnd);
        }

        var parts = new List<SnippetPart>();
        var position = start;

        if (start > 0) {
            parts.Add(new SnippetPart("… ", IsMatch: false));
        }

        foreach (var match in matches.TakeWhile(match => match.End <= end)) {
            AddText(match.Start);
            parts.Add(new SnippetPart(text[match.Start..match.End], IsMatch: true));
            position = match.End;
        }

        AddText(end);

        if (end < text.Length) {
            parts.Add(new SnippetPart(" …", IsMatch: false));
        }

        return parts;

        // The text between the previous match and the given position, when there is any.
        void AddText(int until) {
            if (until > position) {
                parts.Add(new SnippetPart(text[position..until], IsMatch: false));
            }
        }
    }
}
