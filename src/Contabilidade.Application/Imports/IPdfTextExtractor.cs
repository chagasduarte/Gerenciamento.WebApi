namespace Contabilidade.Application.Imports;

/// <summary>Extrai o texto de um PDF (uma linha por linha visual). Não usa OCR: PDF escaneado não tem texto.</summary>
public interface IPdfTextExtractor
{
    string Extract(byte[] pdf);
}
