using System.IO.Compression;
using System.Text;
using System.Xml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace NZCareerPilot.Infrastructure.Resumes;

public static class DocumentReader
{
    private const int MaxText = 100000;
    public static string Extract(Stream content, string fileName, CancellationToken ct)
    {
        try
        {
            Span<byte> signature = stackalloc byte[5];
            content.ReadExactly(signature);
            content.Position = 0;
            var text = Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".pdf" when signature.SequenceEqual("%PDF-"u8) => ReadPdf(content, ct),
                ".docx" when signature[..4].SequenceEqual("PK\x03\x04"u8) => ReadWord(content, ct),
                _ => throw new InvalidDataException("Choose a PDF or DOCX with a matching file extension.")
            };
            text = text.Replace("\0", "").ReplaceLineEndings("\n").Trim();
            if (text.Length == 0) throw new InvalidDataException("No selectable text found. Run OCR on scanned pages before uploading.");
            if (text.Length > MaxText) throw new InvalidDataException("Use a shorter CV (up to 100,000 characters).");
            return text;
        }
        catch (Exception ex) when (ex is not (InvalidDataException or OperationCanceledException or OutOfMemoryException))
        {
            throw new InvalidDataException("Cannot extract this document. Use an unlocked, text-based PDF or DOCX.");
        }
    }

    private static string ReadPdf(Stream content, CancellationToken ct)
    {
        using var pdf = PdfDocument.Open(content);
        if (pdf.NumberOfPages > 30) throw new InvalidDataException("PDFs are limited to 30 pages.");
        var text = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            text.AppendLine(ContentOrderTextExtractor.GetText(page));
            if (text.Length > MaxText) throw new InvalidDataException("The PDF contains too much text.");
        }
        return text.ToString();
    }

    private static string ReadWord(Stream content, CancellationToken ct)
    {
        using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen:true);
        var part = zip.GetEntry("word/document.xml");
        if (part is null || zip.GetEntry("[Content_Types].xml") is null || part.Length > 4_000_000)
            throw new InvalidDataException("Invalid or oversized Word document.");
        using var xml = XmlReader.Create(part.Open(), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4_000_000, CloseInput = true
        });
        var text = new StringBuilder();
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.NamespaceURI is not ("http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                or "http://purl.oclc.org/ooxml/wordprocessingml/main")) continue;
            if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "p") text.AppendLine();
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.LocalName == "t") text.Append(xml.ReadString());
            if (xml.LocalName == "tab") text.Append(' ');
            if (xml.LocalName is "br" or "cr") text.AppendLine();
        }
        return text.ToString();
    }
}
