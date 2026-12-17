using System.Text;
using Contabilidade.Application.Imports;
using Contabilidade.Domain.Common;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Contabilidade.Infrastructure.Imports;

public sealed class PdfTextExtractor : IPdfTextExtractor
{
    private const int MaxPages = 60;

    public string Extract(byte[] pdf)
    {
        try
        {
            using var doc = PdfDocument.Open(pdf);
            if (doc.NumberOfPages > MaxPages) throw new DomainException($"O PDF tem mais de {MaxPages} páginas. Envie o extrato por período.");
            var sb = new StringBuilder();
            foreach (var page in doc.GetPages()) sb.AppendLine(ContentOrderTextExtractor.GetText(page));
            return sb.ToString();
        }
        catch (DomainException) { throw; }
        catch (Exception)
        {
            throw new DomainException("Não consegui abrir o PDF. Ele pode estar protegido por senha ou corrompido; se puder, exporte o extrato em CSV.");
        }
    }
}
