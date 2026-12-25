using System.Text.RegularExpressions;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     A piece of a snippet, exactly as written in the document.
/// </summary>
public sealed record SnippetPart(string Text, bool IsMatch);

/// <summary>
///     Cuts the part of a text around its first match.
/// </summary>
internal static partial class Snippet {
    private const int Length = 240;
    private const int LengthBeforeMatch = 30;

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

        var parts = Split(text, [.. matches.TakeWhile(match => match.End <= end)], start, end);

        if (start > 0) {
            parts.Insert(0, new SnippetPart("… ", IsMatch: false));
        }

        if (end < text.Length) {
            parts.Add(new SnippetPart(" …", IsMatch: false));
        }

        return parts;
    }

    /// <summary>
    ///     The text between <paramref name="start" /> and <paramref name="end" />, with its matches apart.
    ///     <paramref name="matches" /> are in order, without overlaps and within those positions. Line breaks become
    ///     <c>\n</c>.
    /// </summary>
    public static List<SnippetPart> Split(string text, IReadOnlyList<(int Start, int End)> matches, int start, int end) {
        var parts = new List<SnippetPart>();
        var position = start;

        foreach (var match in matches) {
            AddText(match.Start);
            // A term of several words can cross a line.
            parts.Add(new SnippetPart(LineBreak().Replace(text[match.Start..match.End], "\n"), IsMatch: true));
            position = match.End;
        }

        AddText(end);

        return parts;

        // The text between the previous match and the given position, when there is any.
        void AddText(int until) {
            if (until > position) {
                parts.Add(new SnippetPart(LineBreak().Replace(text[position..until], "\n"), IsMatch: false));
            }
        }
    }

    // Word ends paragraphs with \r and table cells with \r\a; \v is a manual line break and \f a page break.
    [GeneratedRegex(@"\r\n|\r\a?|\v|\f")]
    private static partial Regex LineBreak();
}
