using System.Globalization;
using System.Text;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Application.Imports;

public sealed record StatementRow(DateOnly Date, string Description, decimal Amount, bool IsIncome);
public sealed record ParsedStatement(IReadOnlyList<StatementRow> Rows, int SkippedLines, string? Warning = null);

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
        int dateCol = -1, amountCol = -1, debitCol = -1, creditCol = -1;
        List<int> descCols = [];
        for (var i = 0; i < Math.Min(table.Count, 20) && headerIndex < 0; i++)
        {
            var keys = table[i].Select(Key).ToList();
            var d = keys.FindIndex(k => k.StartsWith("data") || k == "date");
            var a = keys.FindIndex(k => k.StartsWith("valor") || k.StartsWith("amount"));
            var deb = keys.FindIndex(k => k.StartsWith("debito") || k.StartsWith("saida"));
            var cre = keys.FindIndex(k => k.StartsWith("credito") || k.StartsWith("entrada"));
            if (d < 0 || (a < 0 && (deb < 0 || cre < 0))) continue;
            headerIndex = i; dateCol = d; amountCol = a; debitCol = deb; creditCol = cre;
            // Bancos como o Inter trazem "Histórico" (tipo da operação) e "Descrição" (quem/o quê): usa as duas.
            descCols = keys.Select((k, idx) => (k, idx)).Where(x => x.idx != d && DescHeaders.Any(x.k.StartsWith)).Select(x => x.idx).ToList();
            if (descCols.Count == 0)
            {
                var fallback = keys.FindIndex(k => k.Length > 0 && k != keys[d] && !k.StartsWith("valor") && !k.StartsWith("saldo") && !k.StartsWith("debito") && !k.StartsWith("credito"));
                if (fallback >= 0) descCols = [fallback];
            }
        }
        if (headerIndex < 0 || descCols.Count == 0)
            throw new DomainException("Não reconheci as colunas do extrato. O arquivo precisa ter data, descrição e valor (ou débito e crédito) no cabeçalho.");

        var rows = new List<StatementRow>();
        var skipped = 0;
        foreach (var cells in table.Skip(headerIndex + 1))
        {
            string Cell(int c) => c >= 0 && c < cells.Count ? cells[c].Trim() : "";
            if (!TryDate(Cell(dateCol), out var date)) { skipped++; continue; }
            var description = Collapse(string.Join(" - ", descCols.Select(Cell).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)));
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

    // ---- PDF ----------------------------------------------------------------------------------------------

    private static readonly string[] Months = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];
    private static readonly System.Text.RegularExpressions.Regex LeadingDate = new(
        @"^\s*(?:(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<y>\d{2,4}))?|(?<iy>\d{4})-(?<im>\d{2})-(?<id>\d{2})|(?<d2>\d{1,2})\s+(?<mon>jan|fev|mar|abr|mai|jun|jul|ago|set|out|nov|dez)[a-z]*\.?(?:\s+(?<y2>\d{4}))?)\b\s*(?<rest>.*)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex AmountToken = new(
        @"(?<![\d.,])(?<neg1>-)?\s?(?:R\$\s?)?(?<p>\()?(?<n>\d{1,3}(?:\.\d{3})*,\d{2}|\d+,\d{2})(?<q>\))?(?<neg2>-)?(?:\s?(?<cd>[CD])\b)?",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly string[] IncomeWords = ["recebid", "credito", "deposito", "salario", "rendimento", "estorno", "reembolso", "devolu", "resgate", "cashback"];

    private static readonly System.Text.RegularExpressions.Regex TableHeader = new(
        @"^\s*data\b.*\b(valor|saldo)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Lê o texto de um extrato em PDF. Um lançamento começa numa linha com data; a descrição pode continuar nas linhas
    /// seguintes (Itaú quebra nomes longos) e termina na linha que fecha com o valor (e, às vezes, o saldo). Linhas de data
    /// só com valor são saldo do dia e são ignoradas. Sem ano na data, usa o ano do documento (ou <paramref name="fallbackYear"/>).
    /// Entrada/saída vem do sinal, de parênteses ou de C/D; se o PDF usa "-" nas saídas, valor sem sinal é entrada. Só quando
    /// nada indica o sinal é que deduz pela descrição, e avisa.
    /// </summary>
    public static ParsedStatement ParsePdfText(string text, int fallbackYear)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new DomainException("O PDF não tem texto selecionável (talvez seja uma imagem escaneada). Exporte o extrato em CSV ou envie um PDF baixado direto do app do banco.");
        if (text.Length > MaxChars * 3) throw new DomainException("O arquivo é grande demais.");

        var yearMatch = System.Text.RegularExpressions.Regex.Match(text, @"\b(20\d{2})\b");
        var year = yearMatch.Success ? int.Parse(yearMatch.Groups[1].Value) : fallbackYear;

        // (data, descrição, valor, sinal explícito: true=entrada, false=saída, null=sem indicação)
        var found = new List<(DateOnly Date, string Description, decimal Value, bool? Income)>();
        var skipped = 0;
        DateOnly pendingDate = default;
        string? pending = null;
        bool sawMinus = false, sawLetters = false;

        void Flush(bool lastChance)
        {
            if (pending is null) return;
            var matches = AmountToken.Matches(pending);
            var tail = TrailingRun(pending, matches);
            if (tail.Count == 0) { if (lastChance) skipped++; pending = null; return; }

            var first = tail[0];
            var description = System.Text.RegularExpressions.Regex.Replace(Collapse(pending[..first.Index]), @"\s[-–]\s*$", "");
            pending = null;
            if (description.Length == 0) return; // data + valor, sem descrição: saldo do dia
            var k = Key(description);
            if (k.StartsWith("saldo") || k.StartsWith("total")) return;
            if (!TryAmount(first.Groups["n"].Value, out var value) || value == 0) { skipped++; return; }

            bool? income = null;
            if (first.Groups["neg1"].Success || first.Groups["neg2"].Success || first.Groups["p"].Success) { income = false; sawMinus = true; }
            else if (first.Groups["cd"].Success) { income = first.Groups["cd"].Value.Equals("C", StringComparison.OrdinalIgnoreCase); sawLetters = true; }
            found.Add((pendingDate, description.Length > 200 ? description[..200] : description, value, income));
            if (found.Count > MaxRows) throw new DomainException($"O extrato tem mais de {MaxRows} lançamentos. Divida o arquivo por período.");
        }

        var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        // Se o documento data os lançamentos com ano (dd/MM/aaaa), um "01/06" no começo de linha é parte da descrição
        // (ex.: "TARIFA ADIANT.DEPOSITANTE 01/06" quebrada em duas linhas), não um novo lançamento.
        var dated = lines.Select(l => LeadingDate.Match(l)).Where(x => x.Success).ToList();
        var fullDates = dated.Count(x => HasYear(x));
        var yearStyle = dated.Count > 0 && fullDates * 2 >= dated.Count;

        foreach (var raw in lines)
        {
            if (TableHeader.IsMatch(raw)) { Flush(true); continue; }
            var m = LeadingDate.Match(raw);
            if (m.Success && yearStyle && !HasYear(m)) m = System.Text.RegularExpressions.Match.Empty;
            if (m.Success)
            {
                if (pending is not null) Flush(true); // lançamento anterior nunca fechou com valor
                if (!TryPdfDate(m, year, out pendingDate)) { skipped++; pending = null; continue; }
                pending = m.Groups["rest"].Value;
            }
            else if (pending is not null) pending += " " + raw.Trim();
            else continue;

            // Fecha assim que o texto acumulado termina em valor.
            var current = pending ?? "";
            if (TrailingRun(current, AmountToken.Matches(current)).Count > 0) Flush(false);
        }
        Flush(true);

        if (found.Count == 0)
            throw new DomainException("Não encontrei lançamentos no PDF. Cada lançamento precisa começar com a data e ter o valor; se o seu banco usa outro layout, exporte em CSV.");

        // Se o documento marca saídas com "-"/parênteses/D, valor sem marca é entrada; só sem nenhuma pista deduz pela descrição.
        var usesMarks = sawMinus && !sawLetters;
        var guessed = 0;
        var rows = new List<StatementRow>(found.Count);
        foreach (var f in found)
        {
            var income = f.Income;
            if (income is null)
            {
                if (usesMarks) income = true;
                else { guessed++; income = IncomeWords.Any(Key(f.Description).Contains); }
            }
            rows.Add(new(f.Date, f.Description, decimal.Round(f.Value, 2), income.Value));
        }
        var warning = guessed > 0
            ? $"O PDF não indica se cada valor é entrada ou saída; deduzi pela descrição em {guessed} linha(s). Confira os tipos antes de importar."
            : null;
        return new(rows, skipped, warning);
    }

    /// <summary>Valores colados no fim do texto (valor e, opcionalmente, saldo); vazio se o texto não termina em valor.</summary>
    private static List<System.Text.RegularExpressions.Match> TrailingRun(string text, System.Text.RegularExpressions.MatchCollection matches)
    {
        var run = new List<System.Text.RegularExpressions.Match>();
        var end = text.TrimEnd().Length;
        for (var i = matches.Count - 1; i >= 0 && run.Count < 3; i--)
        {
            var m = matches[i];
            if (m.Index + m.Length != end) break;
            run.Insert(0, m);
            // o próximo (mais à esquerda) só entra se estiver colado a este, separado por espaço
            end = text[..m.Index].TrimEnd().Length;
        }
        return run;
    }

    private static bool HasYear(System.Text.RegularExpressions.Match m) => m.Groups["y"].Success || m.Groups["iy"].Success || m.Groups["y2"].Success;

    private static bool TryPdfDate(System.Text.RegularExpressions.Match m, int year, out DateOnly date)
    {
        date = default;
        try
        {
            if (m.Groups["iy"].Success) { date = new(int.Parse(m.Groups["iy"].Value), int.Parse(m.Groups["im"].Value), int.Parse(m.Groups["id"].Value)); return true; }
            if (m.Groups["mon"].Success)
            {
                var y = m.Groups["y2"].Success ? int.Parse(m.Groups["y2"].Value) : year;
                date = new(y, Array.IndexOf(Months, m.Groups["mon"].Value.ToLowerInvariant()[..3]) + 1, int.Parse(m.Groups["d2"].Value));
                return true;
            }
            var yy = m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : year;
            if (yy < 100) yy += 2000;
            date = new(yy, int.Parse(m.Groups["m"].Value), int.Parse(m.Groups["d"].Value));
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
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
