using Maf.Rag.Application.Ports;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.Parsers;

internal sealed class PlainTextDocumentParser : IDocumentParser
{
    public bool CanParse(string format) => true;

    public ParsedDocument Parse(string fileName, string content)
    {
        var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        var title = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant();
        var format = string.IsNullOrWhiteSpace(ext) ? "TXT" : ext;

        var sections = string.IsNullOrEmpty(normalized)
            ? Array.Empty<ParsedDocumentSection>()
            : new[] { new ParsedDocumentSection(null, normalized) };

        return new ParsedDocument(title, format, sections);
    }
}
