using System.IO.Compression;
using System.Text;

namespace Nameless.InfoPhoenix.Web.Documents;

internal static class ZipFiles {
    public static byte[] Create(Encoding encoding, params (string Name, string Content)[] entries) {
        using var buffer = new MemoryStream();

        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true)) {
            foreach (var (name, content) in entries) {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), encoding);

                writer.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
