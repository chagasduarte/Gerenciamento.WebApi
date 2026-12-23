using System.Globalization;
using System.Text.RegularExpressions;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Application.Imports;

/// <param name="PurchaseDate">Dia da compra. Nas parceladas, é o dia da compra original (da 1ª parcela).</param>
/// <param name="CardEnding">Final do cartão físico/virtual a que a linha pertence (a fatura reúne vários).</param>
public sealed record InvoiceLine(
    DateOnly PurchaseDate, string Description, decimal Amount, int? InstallmentNumber, int? InstallmentTotal, string? CardEnding);

/// <param name="ClosingDate">Dia em que a fatura foi gerada (fechamento), quando o documento o traz.</param>
/// <param name="ExpensesTotal">"Despesas do mês" impresso na fatura: serve para conferir a leitura.</param>
/// <param name="HasOtherCredits">Há créditos que não são pagamento da fatura anterior (estornos, cashback).</param>
public sealed record ParsedInvoice(
    DateOnly DueDate, DateOnly? ClosingDate, decimal? InvoiceTotal, decimal? ExpensesTotal,
    IReadOnlyList<InvoiceLine> Lines, int IgnoredCredits, decimal IgnoredCreditsTotal, bool HasOtherCredits, string? Warning);

/// <summary>
/// Lê a fatura de cartão do Inter (PDF) sem IA: o formato é fixo, e datas e parcelas precisam ser exatas.
/// Só as despesas viram linhas; créditos ("+ R$", como o pagamento da fatura anterior) são contados e ignorados.
/// </summary>
public static partial class InvoiceStatementParser
{
    public const int MaxLines = 1000;

    private static readonly Dictionary<string, int> Months = new()
    {
        ["jan"] = 1, ["fev"] = 2, ["mar"] = 3, ["abr"] = 4, ["mai"] = 5, ["jun"] = 6,
        ["jul"] = 7, ["ago"] = 8, ["set"] = 9, ["out"] = 10, ["nov"] = 11, ["dez"] = 12,
    };

    [GeneratedRegex(@"^(?<d>\d{1,2}) de (?<m>[a-zç]{3,4})\.? (?<y>\d{4}) (?<desc>.+?) - (?<plus>\+ )?R\$ ?(?<v>\d{1,3}(?:\.\d{3})*,\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"^\d{1,2} de [a-zç]{3,4}\.? \d{4} ", RegexOptions.IgnoreCase)]
    private static partial Regex LineStartRegex();

    [GeneratedRegex(@"^Total CART[ÃA]O \d{4}\*+(?<end>\d{4}) R\$ ?(?<v>\d{1,3}(?:\.\d{3})*,\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex CardTotalRegex();

    [GeneratedRegex(@"\s*\(Parcela (?<n>\d{1,3}) de (?<t>\d{1,3})\)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex InstallmentRegex();

    [GeneratedRegex(@"Despesas do m[êe]s\s+R\$ ?(?<v>\d{1,3}(?:\.\d{3})*,\d{2})", RegexOptions.IgnoreCase)]
    private static partial Regex MonthExpensesRegex();

    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}$")]
    private static partial Regex DateOnlyRegex();

    /// <summary>É a fatura do Inter: tem o bloco "Despesas da fatura" e a data de vencimento.</summary>
    public static bool LooksLikeInvoice(string text) =>
        text.Contains("Despesas da fatura", StringComparison.OrdinalIgnoreCase)
        && text.Contains("Data de Vencimento", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parece fatura de cartão de outro banco (não sabemos ler): melhor avisar do que misturar com extrato.</summary>
    public static bool LooksLikeUnsupportedInvoice(string text) =>
        !LooksLikeInvoice(text)
        && text.Contains("fatura", StringComparison.OrdinalIgnoreCase)
        && text.Contains("vencimento", StringComparison.OrdinalIgnoreCase)
        && (text.Contains("pagamento mínimo", StringComparison.OrdinalIgnoreCase)
            || text.Contains("limite de crédito", StringComparison.OrdinalIgnoreCase)
            || text.Contains("limite total", StringComparison.OrdinalIgnoreCase));

    public static ParsedInvoice Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("A fatura está vazia.");
        var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None).Select(l => l.Trim()).ToList();

        var due = DateAfter(lines, "Data de Vencimento") ?? throw new DomainException("Não encontrei a data de vencimento da fatura.");
        var closing = DateAfter(lines, "DATA DOCUMENTO");
        var total = AmountAfter(lines, "Total da sua fatura");
        var monthExpenses = MonthExpensesRegex().Match(text) is { Success: true } m && TryMoney(m.Groups["v"].Value, out var me) ? me : (decimal?)null;

        // As despesas ficam entre o primeiro "Despesas da fatura" e a seção da próxima fatura / limite.
        var start = lines.FindIndex(l => l.Equals("Despesas da fatura", StringComparison.OrdinalIgnoreCase));
        if (start < 0) throw new DomainException("Não encontrei as despesas da fatura.");
        var end = lines.FindIndex(start, l =>
            l.StartsWith("Limite de crédito total:", StringComparison.OrdinalIgnoreCase)
            || l.StartsWith("Próxima fatura", StringComparison.OrdinalIgnoreCase));
        if (end < 0) end = lines.Count;

        var result = new List<InvoiceLine>();
        var group = new List<InvoiceLine>();
        var groupWarnings = new List<string>();
        var credits = 0;
        var creditsTotal = 0m;
        var otherCredits = false;

        for (var i = start + 1; i < end; i++)
        {
            var line = lines[i];
            if (line.Length == 0) continue;

            if (CardTotalRegex().Match(line) is { Success: true } totalLine)
            {
                // "Total CARTÃO ****1234" fecha o grupo de linhas daquele cartão.
                var ending = totalLine.Groups["end"].Value;
                var sum = group.Sum(g => g.Amount);
                if (TryMoney(totalLine.Groups["v"].Value, out var printed) && printed != sum)
                    groupWarnings.Add($"cartão final {ending}: li R$ {sum:N2}, a fatura diz R$ {printed:N2}");
                result.AddRange(group.Select(g => g with { CardEnding = ending }));
                group.Clear();
                continue;
            }

            if (!LineStartRegex().IsMatch(line)) continue;

            // Descrição longa pode quebrar em duas linhas no PDF: junta até achar o valor.
            var candidate = line;
            var match = LineRegex().Match(candidate);
            for (var extra = 1; !match.Success && extra <= 2 && i + extra < end; extra++)
            {
                var next = lines[i + extra];
                if (next.Length == 0 || LineStartRegex().IsMatch(next) || CardTotalRegex().IsMatch(next)) break;
                candidate += " " + next;
                match = LineRegex().Match(candidate);
                if (match.Success) i += extra;
            }
            if (!match.Success) continue;

            var key = match.Groups["m"].Value.ToLowerInvariant()[..3];
            if (!Months.TryGetValue(key, out var month)) continue;
            var day = int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture);
            var year = int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture);
            if (day < 1 || day > DateTime.DaysInMonth(year, month) || !TryMoney(match.Groups["v"].Value, out var amount) || amount <= 0) continue;
            var purchase = new DateOnly(year, month, day);
            var description = Clean(match.Groups["desc"].Value, out var number, out var count);

            if (match.Groups["plus"].Success)
            {
                credits++;
                creditsTotal += amount;
                if (!CategoryMapper.SortKey(description).Contains("pagamento")) otherCredits = true;
                continue;
            }
            if (description.Length == 0) continue;

            group.Add(new InvoiceLine(purchase, description, amount, number, count, null));
            if (result.Count + group.Count > MaxLines)
                throw new DomainException($"A fatura tem mais de {MaxLines} despesas. Divida o arquivo.");
        }
        result.AddRange(group); // sem "Total CARTÃO" no fim: mantém o que foi lido, sem final de cartão

        if (result.Count == 0) throw new DomainException("Não encontrei despesas nesta fatura.");

        string? warning = null;
        var read = result.Sum(l => l.Amount);
        if (monthExpenses is { } expected && read != expected)
            warning = $"A soma das despesas lidas (R$ {read:N2}) não bate com as despesas do mês na fatura (R$ {expected:N2}). Confira se alguma linha ficou de fora.";
        else if (monthExpenses is null && groupWarnings.Count > 0)
            warning = "A leitura não bate com os totais da fatura (" + string.Join("; ", groupWarnings) + "). Confira as linhas.";

        return new ParsedInvoice(due, closing, total, monthExpenses, result, credits, creditsTotal, otherCredits, warning);
    }

    /// <summary>Tira "(Parcela 03 de 06)" da descrição e devolve a parcela. "1 de 1" não é parcelamento.</summary>
    private static string Clean(string raw, out int? number, out int? total)
    {
        number = total = null;
        var m = InstallmentRegex().Match(raw);
        if (m.Success)
        {
            var n = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            var t = int.Parse(m.Groups["t"].Value, CultureInfo.InvariantCulture);
            if (t > 1 && n >= 1 && n <= t && t <= 72) { number = n; total = t; }
            raw = InstallmentRegex().Replace(raw, " ");
        }
        var description = Regex.Replace(raw, @"\s+", " ").Trim();
        return description.Length > 200 ? description[..200] : description;
    }

    private static DateOnly? DateAfter(List<string> lines, string label)
    {
        var i = lines.FindIndex(l => l.Equals(label, StringComparison.OrdinalIgnoreCase));
        if (i < 0) return null;
        for (var j = i + 1; j < Math.Min(lines.Count, i + 4); j++)
            if (DateOnlyRegex().IsMatch(lines[j]) && DateOnly.TryParseExact(lines[j], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d;
        return null;
    }

    private static decimal? AmountAfter(List<string> lines, string label)
    {
        var i = lines.FindIndex(l => l.Equals(label, StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= lines.Count) return null;
        var m = Regex.Match(lines[i + 1], @"R\$ ?(?<v>\d{1,3}(?:\.\d{3})*,\d{2})");
        return m.Success && TryMoney(m.Groups["v"].Value, out var v) ? v : null;
    }

    private static bool TryMoney(string text, out decimal value) =>
        decimal.TryParse(text.Replace(".", "").Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
}
