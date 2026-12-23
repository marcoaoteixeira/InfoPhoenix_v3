using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads the text of .xps files (a ZIP with one XML for each page). Scanned pages have no text.
/// </summary>
public sealed class XpsDocumentReader : IDocumentReader {
    // The ZIP is not in page order, and 2 must come before 10.
    private static readonly StringComparer PageOrder = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering);

    public string Extension => ".xps";

    public Task<string> ReadAsync(string path, CancellationToken ct = default) {
        // Sharing everything reads files open in another program without blocking its save.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var pages = zip.Entries.Where(entry => entry.FullName.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase))
                       .OrderBy(entry => entry.FullName, PageOrder)
                       .ToList();

        if (pages.Count == 0) {
            throw new InvalidDataException("The file has no page.");
        }

        var text = new StringBuilder();

        foreach (var page in pages) {
            ct.ThrowIfCancellationRequested();

            using var content = page.Open();
            string? line = null;

            foreach (var glyphs in XDocument.Load(content).Descendants().Where(element => element.Name.LocalName == "Glyphs")) {
                var originY = (string?)glyphs.Attribute("OriginY");

                if (originY != line) {
                    text.AppendLine();
                    line = originY;
                }

                var value = (string?)glyphs.Attribute("UnicodeString") ?? string.Empty;

                // A leading "{}" only escapes a text that starts with "{".
                text.Append(value.StartsWith("{}", StringComparison.Ordinal) ? value[2..] : value);
            }

            text.AppendLine();
        }

        return Task.FromResult(text.ToString());
    }
}
