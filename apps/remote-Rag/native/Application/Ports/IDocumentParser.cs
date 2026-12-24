using Maf.Rag.Domain;

namespace Maf.Rag.Application.Ports;

internal interface IDocumentParser
{
    bool CanParse(string format);
    ParsedDocument Parse(string fileName, string content);
}
