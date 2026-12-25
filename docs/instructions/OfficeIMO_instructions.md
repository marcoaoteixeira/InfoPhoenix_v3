# Text extraction with OfficeIMO: instructions for Claude Code

## Goal

Extract all the text from `.doc`, `.docx`, `.rtf`, `.xps` and `.pdf` files in this application using OfficeIMO (MIT license). Only the text matters; formatting may be lost. **Text lost without warning is the worst possible defect here.** When in doubt between returning incomplete text and failing with a clear error, fail.

## How to carry out the work

1. **Read before changing.** Find out: .NET versions in the `.csproj` files, the operating system it runs on, use of `Directory.Packages.props`, the patterns for dependency injection, errors, logs and tests, and whether some code already reads these formats.
2. **Present a plan and wait for approval.** List the files you will create or change, where the extraction will be called, and what happens to the current code it replaces.
3. **Implement in small steps**, in the order of the "Steps" section. Build and run the tests at the end of each one.
4. **Follow the project's conventions** (names, folders, language of the comments, style). The code below is a reference for behavior, not for style.
5. **Keep to the scope.** Do not refactor code unrelated to the task, do not update other packages, and do not change existing public contracts without asking.
6. **Do not commit or push** without an explicit request.

### Stop and ask when

- The project is not on .NET 8 or later. The reference code uses C# 11 features and needs to be adapted for .NET Framework.
- Another library already does part of this work.
- A package that is not in the list below is needed, whatever its license.
- It is not clear what the application should do with a file that is password-protected, corrupt, too large or without text.
- A real file fails and the only way out seems to be ignoring the error.

## Packages

Pin the exact version of all four:

```bash
dotnet add package OfficeIMO.Word --version 4.0.1
dotnet add package OfficeIMO.Rtf --version 4.0.1
dotnet add package OfficeIMO.Pdf --version 4.0.1
dotnet add package OfficeIMO.Xps --version 4.0.1
```

- If the project uses central package management, declare the versions in `Directory.Packages.props`.
- **Do not use** `OfficeIMO.Reader.*` or `GetText()` for this task. The reason is in "Confirmed pitfalls".
- The API changed a lot between major versions. Examples from the web written for 1.x, 2.x or 3.x may not compile. If something does not match, check the code of version 4.0.1 at https://github.com/EvotecIT/OfficeIMO (commit `39781f2`). Do not make up method names.

## How to read each format

| Format | How to read |
|---|---|
| `.docx` | Directly from the XML of the package, with `ZipArchive` and `XmlReader` |
| `.doc` | `WordDocument.Load`, save as `.docx` in memory and read the XML |
| `.docx` with a password | Same as `.doc`, giving the password |
| `.rtf` | `RtfDocument.Load`, going through blocks, headers, footers and notes |
| `.xps`, `.oxps` | `XpsDocument.Load`, with `ExtractText()` for each page |
| `.pdf` | `PdfDocument.Load` with `IncludeArtifactText = true`, then `ExtractText()` |

`.docx` does not go through OfficeIMO on purpose: in the tests, reading the XML directly kept text from text boxes and content controls that the OfficeIMO reader lost.

## Reference implementation

Compiled and tested on .NET 10 on Linux. Split it into files and adjust the namespaces to the project, but keep the commented options: each one fixes a loss of text that was observed.

```csharp
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using OfficeIMO;
using OfficeIMO.Pdf;
using OfficeIMO.Rtf;
using OfficeIMO.Word;
using OfficeIMO.Xps;

public interface ITextExtractor
{
    string Extract(byte[] content, string fileName, string? password = null, CancellationToken cancellationToken = default);
}

public sealed class OfficeImoTextExtractor : ITextExtractor
{
    private const long MaxInputBytes = 100L * 1024 * 1024;
    private const long MaxWordXmlBytes = 256L * 1024 * 1024;

    public string Extract(byte[] content, string fileName, string? password = null, CancellationToken cancellationToken = default)
    {
        if (content.LongLength > MaxInputBytes) throw new InvalidDataException("The file exceeds the configured maximum size.");

        // RTF saved with the .doc extension is common, so the content takes priority.
        if (content.AsSpan().StartsWith(@"{\rtf"u8)) return ReadRtf(content, cancellationToken);

        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".doc" or ".docx" => ReadWordXmlText(IsZip(content) ? content : ConvertToDocx(content, password, cancellationToken), cancellationToken),
            ".rtf" => ReadRtf(content, cancellationToken),
            ".xps" or ".oxps" => ReadXps(content, cancellationToken),
            ".pdf" => ReadPdf(content, password, cancellationToken),
            var extension => throw new NotSupportedException($"Unsupported format: '{extension}'."),
        };
    }

    // Reads binary .doc and encrypted .docx and returns a plain .docx in memory.
    private static byte[] ConvertToDocx(byte[] content, string? password, CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(content, writable: false);
        using var document = WordDocument.Load(input, new WordLoadOptions { Password = password }, cancellationToken);
        using var output = new MemoryStream();
        var saveOptions = new WordSaveOptions
        {
            Format = WordFileFormat.Docx,
            Password = null,                      // explicit null: saves without encryption
            LossPolicy = OfficeLossPolicy.Report, // without this, the conversion of most .doc files is refused
        };
        document.Save(output, saveOptions, cancellationToken);
        return output.ToArray();
    }

    // IncludeArtifactText: without it, headers, footers and page numbers disappear without warning.
    private static string ReadPdf(byte[] content, string? password, CancellationToken cancellationToken)
    {
        var options = new PdfLoadOptions { IncludeArtifactText = true, Password = password };
        return PdfDocument.Load(content, options, cancellationToken).ExtractText(cancellationToken: cancellationToken).Trim();
    }

    private static string ReadRtf(byte[] content, CancellationToken cancellationToken)
    {
        var document = RtfDocument.Load(content, cancellationToken: cancellationToken);
        var text = new StringBuilder();
        foreach (var block in document.Blocks) AppendRtfBlock(text, block);
        foreach (var part in document.HeaderFooters)
            foreach (var paragraph in part.Paragraphs) AppendRtfBlock(text, paragraph);
        foreach (var note in document.Notes)
            foreach (var paragraph in note.Paragraphs) AppendRtfBlock(text, paragraph);
        return text.ToString().Trim();
    }

    private static void AppendRtfBlock(StringBuilder text, IRtfBlock block)
    {
        switch (block)
        {
            case RtfParagraph paragraph: text.AppendLine(paragraph.ToPlainText()); break;
            case RtfShape shape: text.AppendLine(shape.ToPlainText()); break;
            case RtfObject embedded: text.AppendLine(embedded.ToPlainText()); break;
            case RtfTable table:
                foreach (var cell in table.Rows.SelectMany(row => row.Cells))
                    foreach (var inner in cell.Blocks) AppendRtfBlock(text, inner);
                break;
        }
    }

    private static string ReadXps(byte[] content, CancellationToken cancellationToken)
    {
        var document = XpsDocument.Load(content, cancellationToken: cancellationToken);
        return string.Join("\n\n", document.Pages.Select(page => page.ExtractText())).Trim();
    }

    // A .docx is a ZIP. A password-protected .docx is not: it comes inside an OLE container.
    private static bool IsZip(byte[] content) => content.AsSpan().StartsWith("PK"u8);

    // Reads all the text (w:t) of the body, headers, footers and notes, including text boxes and content controls.
    private static string ReadWordXmlText(byte[] docx, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        using var zip = new ZipArchive(new MemoryStream(docx, writable: false), ZipArchiveMode.Read);
        var parts = zip.Entries
            .Where(e => Regex.IsMatch(e.FullName, @"^[/\\]?word[/\\](document|header|footer|footnotes|endnotes)\d*\.xml$", RegexOptions.IgnoreCase))
            .OrderBy(e => e.Name.StartsWith("document", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (parts.Count == 0) throw new InvalidDataException("The package does not contain a Word document.");
        if (parts.Sum(e => e.Length) > MaxWordXmlBytes) throw new InvalidDataException("The XML of the document exceeds the configured maximum size.");

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        foreach (var part in parts)
        {
            using var stream = part.Open();
            using var xml = XmlReader.Create(stream, settings);
            xml.Read();
            while (!xml.EOF)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Fallback")
                {
                    xml.Skip(); // mc:Fallback repeats the content of mc:Choice
                    continue;
                }
                var isWord = xml.NamespaceURI.Contains("wordprocessingml", StringComparison.Ordinal);
                if (isWord && xml.NodeType == XmlNodeType.Element)
                {
                    if (xml.LocalName == "t")
                    {
                        text.Append(xml.ReadElementContentAsString()); // already moves to the next node
                        continue;
                    }
                    if (xml.LocalName == "tab") text.Append('\t');
                    else if (xml.LocalName is "br" or "cr" or "p") text.Append('\n');
                    else if (xml.LocalName == "noBreakHyphen") text.Append('-');
                }
                else if (isWord && xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "p") text.Append('\n');
                xml.Read();
            }
            text.Append('\n');
        }
        return Regex.Replace(text.ToString(), @"\n{3,}", "\n\n").Trim();
    }
}
```

The API is synchronous and uses CPU. In ASP.NET or in a graphical interface, follow the project's pattern for heavy work (a queue, a background service, or `Task.Run` in a graphical interface). The class keeps no state and can be registered as a singleton.

## Confirmed pitfalls

Do not "simplify" the code in a way that brings these problems back:

| If you do this | This happens |
|---|---|
| `OfficeDocumentReader` with default options | Tables are cut at 200 rows; the only sign is a diagnostic |
| `GetText()` on documents with a table | Text that is not in the original appears (`Column 1`, `Column 2`...) |
| `GetText()` on `.rtf` with a table | The text of the table may come out twice |
| PDF without `IncludeArtifactText = true` | Headers, footers and page numbers disappear without warning |
| Saving a converted `.doc` without `LossPolicy = Report` | Most files are refused with `OfficeConversionException` |
| Saving a password-protected `.docx` without `Password = null` | The result is encrypted again and cannot be read |
| Reading `w:t` without skipping `mc:Fallback` | The text of text boxes comes out twice |

## Known limitations

Do not try to solve these without talking to me. Log them and treat them as a failure or a warning.

- **`.doc` with certain images:** fails with `OfficeInvalidFileException` and the message "The stream does not contain a supported image payload". I found no option that works around it.
- **Very old `.doc`:** Word 2 and some Word 6/95 files are not supported. Some Word 95 files open, but with part of the text missing.
- **`.doc` with a password:** the files tested failed to open; do not assume that it works.
- **Scanned PDF:** has no text and returns an empty result. It needs OCR, which is out of scope.
- **PDF with a form:** values filled in fields may not appear.
- **PDF whose author forbids extraction:** throws `PdfPermissionDeniedException`. Do not bypass the restriction with `PermissionPolicy`.
- **XPS:** the text comes out in the order in which it was written to the file, which may differ from the visual order.
- **Left out of the Word extraction:** comments, text inside charts and SmartArt, and embedded files.

## Error handling

| Exception | Meaning |
|---|---|
| `OfficeIMO.OfficePasswordException` | The password is missing or wrong |
| `OfficeIMO.OfficeInvalidFileException` | Corrupt file or unsupported variant |
| `OfficeIMO.OfficeLimitExceededException` | A safety limit was reached |
| `OfficeIMO.Pdf.PdfPermissionDeniedException` | The PDF forbids extraction |
| `InvalidDataException`, `XmlException` | Corrupt or invalid `.docx` |
| `NotSupportedException` | Unsupported extension |

- Convert these exceptions to the project's error pattern, keeping the original exception.
- Never return an empty string in place of an error.
- If the extraction ends without an error but also without text, tell the caller. For PDF, the likely cause is a scanned document.
- Do not write document content or passwords to the log. Record the format, size, duration and type of error.
- Treat the files as untrusted: keep the size limits and the DTD prohibition, and adjust the values to the reality of the application.

## Steps

1. **Packages and build.** Add the four packages and the reference class. Stop if the API does not match the installed version.
2. **Automated tests** (next section), before connecting the extraction to the application.
3. **Integration.** Register `ITextExtractor` in the dependency injection and call it at the point approved in the plan. The rest of the application must depend only on the interface, never on OfficeIMO types.
4. **Errors and logs**, as described in the previous section.
5. **Validation with real files.** Ask me for a folder with samples. Do not copy these files to the repository.

## Required tests

Use the project's test framework. Prefer small files without real data, and check for specific text, not just "is not empty".

- [ ] Each of the five formats returns the expected text, with correct accents (`ação`, `ç`, `ã`).
- [ ] Table with 500 rows in `.docx`, `.doc` and `.rtf`: the first and the last row appear, and each one only once.
- [ ] No result contains `Column 1` when the original does not.
- [ ] Header and footer appear in `.docx`, `.doc`, `.rtf` and `.pdf`.
- [ ] `.docx` with a footnote, a text box and a content control: the three texts appear once.
- [ ] RTF and `.docx` files renamed to `.doc` are read correctly.
- [ ] `.docx` with a password: works with the right password and fails with a wrong one or without one.
- [ ] A corrupt file and an unknown extension give an error, not empty text.
- [ ] A PDF without text is reported as such.
- [ ] Simultaneous calls on the same instance return the right results.

If a test file that you cannot generate is missing (a binary `.doc` or an `.xps`, for example), ask me for it. Do not skip the test silently.

## Reference results

Measured with the test files of Apache POI and Apache Tika, which include many problematic cases. "Complete" files are those with at least 99% of the words of an independent reference, except for `.docx`, where the reference is the XML itself.

| Format | Files | Opened | Complete |
|---|---|---|---|
| `.doc` | 155 | 135 | 119 |
| `.docx` | 127 | 127 | 127 |
| `.rtf` | 23 | 23 | 18 |
| `.xps` | 6 | 6 | 5 |
| `.pdf` | 39 | 39 | 24 |

The measurement used the repository code of 2026-12-25, slightly newer than package 4.0.1. That version already includes a fix for lost text in RTF, so the published package may give slightly different results.

## When finished

Deliver a short summary with:

- files created and changed;
- the result of the build and the tests, with the real numbers;
- the result for each format in the samples folder: how many opened, how many failed and why;
- the decisions you made and what is still pending.

If something was not tested, say so clearly.
