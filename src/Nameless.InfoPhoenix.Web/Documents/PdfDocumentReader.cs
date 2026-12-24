using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads the text of PDF files. A scanned PDF has only images, so its text is empty.
/// </summary>
public sealed class PdfDocumentReader : IDocumentReader {
    public string Extension => ".pdf";

    public Task<string> ReadAsync(string path, CancellationToken ct = default) {
        // Sharing everything reads files open in another program without blocking its save.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var document = PdfDocument.Open(stream);
        var text = new StringBuilder();

        foreach (var page in document.GetPages()) {
            ct.ThrowIfCancellationRequested();
            // The line break keeps the last word of a page apart from the first of the next.
            text.AppendLine(ContentOrderTextExtractor.GetText(page, addDoubleNewline: true));
        }

        return Task.FromResult(text.ToString());
    }
}
