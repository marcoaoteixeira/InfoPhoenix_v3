using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads the text of .docx files (a ZIP with XML inside): body, headers, footers, notes and comments.
/// </summary>
public sealed partial class DocxDocumentReader : IDocumentReader {
    public string Extension => ".docx";

    public Task<string> ReadAsync(string path, CancellationToken ct = default) {
        // Sharing everything reads files open in another program without blocking its save.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var parts = zip.Entries.Where(entry => TextPart().IsMatch(entry.FullName)).ToList();

        if (!parts.Any(part => part.FullName.StartsWith("word/document", StringComparison.Ordinal))) {
            throw new InvalidDataException("The file has no document part.");
        }

        var text = new StringBuilder();

        foreach (var part in parts) {
            ct.ThrowIfCancellationRequested();

            using var content = part.Open();

            Append(XDocument.Load(content).Root!, text);
        }

        return Task.FromResult(text.ToString());
    }

    [GeneratedRegex(@"^word/(document|header|footer|footnotes|endnotes|comments)\d*\.xml$")]
    private static partial Regex TextPart();

    // By local name, so the namespaces of the "strict" variant are read too.
    private static void Append(XElement element, StringBuilder text) {
        switch (element.Name.LocalName) {
            // Runs are joined with nothing between them: Word splits words over runs.
            case "t":
                text.Append(element.Value);
                break;
            // Also before: a text box is a paragraph inside another.
            case "p":
                text.Append('\n');
                AppendChildren(element, text);
                text.Append('\n');
                break;
            case "tab" or "ptab" or "br" or "cr":
                text.Append(' ');
                break;
            case "noBreakHyphen":
                text.Append('-');
                break;
            // Repeats the text boxes for older programs.
            case "Fallback":
                break;
            default:
                AppendChildren(element, text);
                break;
        }
    }

    private static void AppendChildren(XElement element, StringBuilder text) {
        foreach (var child in element.Elements()) {
            Append(child, text);
        }
    }
}
