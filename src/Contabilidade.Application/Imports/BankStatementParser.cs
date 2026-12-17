using System.Globalization;
using System.Text;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Application.Imports;

public sealed record StatementRow(DateOnly Date, string Description, decimal Amount, bool IsIncome);
public sealed record ParsedStatement(IReadOnlyList<StatementRow> Rows, int SkippedLines);

/// <summary>
/// Lê o CSV de extrato dos bancos brasileiros sem depender de IA: detecta o separador, o cabeçalho e as colunas
/// (data, descrição, valor ou débito/crédito), datas dd/MM/aaaa ou aaaa-MM-dd e valores "1.234,56" ou "-1234.56".
/// Valor negativo (ou coluna de débito) é saída; positivo (ou crédito) é entrada. Linhas de saldo são ignoradas.
/// </summary>
public static class BankStatementParser
{
    public const int MaxRows = 1000;
    public const int MaxChars = 1_000_000;

    private static readonly string[] DescHeaders = ["descri", "histor", "lanca", "estabelec", "memo", "detalhe", "identifica"];

    public static ParsedStatement Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("O arquivo está vazio.");
        if (text.Length > MaxChars) throw new DomainException("O arquivo é grande demais (máximo 1 MB).");

        var lines = text.TrimStart('\uFEFF').Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
            .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        var delimiter = DetectDelimiter(lines.Take(20));
        var table = lines.Select(l => SplitLine(l, delimiter)).ToList();

        // Cabeçalho: primeira linha (entre as 20 primeiras) com uma coluna de data e uma de valor/débito/crédito.
        var headerIndex = -1;
        int dateCol = -1, descCol = -1, amountCol = -1, debitCol = -1, creditCol = -1;
        for (var i = 0; i < Math.Min(table.Count, 20) && headerIndex < 0; i++)
        {
            var keys = table[i].Select(Key).ToList();
            var d = keys.FindIndex(k => k.StartsWith("data") || k == "date");
            var a = keys.FindIndex(k => k.StartsWith("valor") || k.StartsWith("amount"));
            var deb = keys.FindIndex(k => k.StartsWith("debito") || k.StartsWith("saida"));
            var cre = keys.FindIndex(k => k.StartsWith("credito") || k.StartsWith("entrada"));
            if (d < 0 || (a < 0 && (deb < 0 || cre < 0))) continue;
            headerIndex = i; dateCol = d; amountCol = a; debitCol = deb; creditCol = cre;
            descCol = keys.FindIndex(k => DescHeaders.Any(k.StartsWith));
            if (descCol < 0) descCol = keys.FindIndex(k => k.Length > 0 && k != keys[d] && !k.StartsWith("valor") && !k.StartsWith("saldo") && !k.StartsWith("debito") && !k.StartsWith("credito"));
        }
        if (headerIndex < 0 || descCol < 0)
            throw new DomainException("Não reconheci as colunas do extrato. O arquivo precisa ter data, descrição e valor (ou débito e crédito) no cabeçalho.");

        var rows = new List<StatementRow>();
        var skipped = 0;
        foreach (var cells in table.Skip(headerIndex + 1))
        {
            string Cell(int c) => c >= 0 && c < cells.Count ? cells[c].Trim() : "";
            if (!TryDate(Cell(dateCol), out var date)) { skipped++; continue; }
            var description = Collapse(Cell(descCol));
            if (description.Length == 0 || Key(description).StartsWith("saldo")) { skipped++; continue; }

            decimal amount;
            bool income;
            if (amountCol >= 0 && TryAmount(Cell(amountCol), out var v))
            {
                if (v == 0) { skipped++; continue; }
                income = v > 0; amount = Math.Abs(v);
            }
            else
            {
                var hasDebit = debitCol >= 0 && TryAmount(Cell(debitCol), out var deb) && deb != 0;
                var hasCredit = creditCol >= 0 && TryAmount(Cell(creditCol), out var cre) && cre != 0;
                if (hasDebit == hasCredit) { skipped++; continue; }
                income = hasCredit;
                TryAmount(Cell(income ? creditCol : debitCol), out amount);
                amount = Math.Abs(amount);
            }
            rows.Add(new(date, description.Length > 200 ? description[..200] : description, decimal.Round(amount, 2), income));
            if (rows.Count > MaxRows) throw new DomainException($"O extrato tem mais de {MaxRows} lançamentos. Divida o arquivo por período.");
        }
        if (rows.Count == 0) throw new DomainException("Não encontrei lançamentos válidos no arquivo.");
        return new(rows, skipped);
    }

    private static char DetectDelimiter(IEnumerable<string> sample)
    {
        var lines = sample.ToList();
        return new[] { ';', '\t', ',' }.MaxBy(c => lines.Sum(l => l.Count(x => x == c)));
    }

    /// <summary>Divide uma linha respeitando aspas ("a;b" fica numa célula só).</summary>
    private static List<string> SplitLine(string line, char delimiter)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == delimiter && !quoted) { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        cells.Add(sb.ToString());
        return cells;
    }

    private static string Key(string s) => CategoryMapper.SortKey(s).Trim();
    private static string Collapse(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool TryDate(string s, out DateOnly date)
    {
        s = s.Trim();
        if (s.Length > 10) s = s[..10]; // ignora hora ("2026-12-10T09:00")
        return DateOnly.TryParseExact(s, ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "dd.MM.yyyy"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>"1.234,56", "-1234,56", "R$ 1.234,56", "1234.56", "(150,00)" e "150,00-" viram decimal.</summary>
    public static bool TryAmount(string raw, out decimal value)
    {
        value = 0;
        var s = raw.Trim().Replace("R$", "").Replace(" ", "").Replace("\u00A0", "");
        if (s.Length == 0) return false;
        var negative = s.StartsWith('-') || s.EndsWith('-') || (s.StartsWith('(') && s.EndsWith(')'));
        s = s.Trim('-', '+', '(', ')');
        var comma = s.LastIndexOf(',');
        var dot = s.LastIndexOf('.');
        // O separador decimal é o último dos dois; o outro é de milhar.
        s = comma > dot ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return false;
        value = negative ? -v : v;
        return true;
    }
}
