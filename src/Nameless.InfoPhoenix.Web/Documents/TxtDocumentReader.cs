using System.Text;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads plain text files: UTF-8 (or UTF-16 with a BOM), falling back to Windows-1252 for older files.
/// </summary>
public sealed class TxtDocumentReader : IDocumentReader {
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Taken from the provider so no global registration is needed.
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    public string Extension => ".txt";

    public async Task<string> ReadAsync(string path, CancellationToken ct = default) {
        // Sharing everything reads files open in another program without blocking its save.
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        try {
            using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);

            return await reader.ReadToEndAsync(ct);
        }
        catch (DecoderFallbackException) {
            // Not UTF-8. Windows-1252 maps every byte, so this second read cannot fail to decode.
            stream.Position = 0;

            using var reader = new StreamReader(stream, Windows1252, detectEncodingFromByteOrderMarks: false);

            return await reader.ReadToEndAsync(ct);
        }
    }
}