using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Common;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Users;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Application.Imports;

public sealed record StatementItemDto(
    DateOnly Date, string Description, decimal Amount, string Type, Guid? CategoryId, string? CategoryName, bool Duplicate,
    string? Kind = null, bool NeedsAi = false);

public sealed record StatementPreviewDto(IReadOnlyList<StatementItemDto> Items, int Skipped, int Duplicates, string? Warning = null);

public sealed record StatementItemCommand(string Type, string Description, decimal Amount, DateOnly Date, Guid? CategoryId);

public sealed record StatementImportResult(int Created);

/// <summary>Lê o CSV e devolve a prévia (com categoria sugerida e duplicatas). Não grava nada.</summary>
public sealed class PreviewStatement(
    ITransactionRepository transactions, ICategoryRepository categories, IUserRepository users,
    IPdfTextExtractor pdf, IClock clock)
{
    public const int MaxPdfBytes = 10_000_000;

    /// <param name="csv">Texto do CSV (ou nulo, se vier PDF).</param>
    /// <param name="pdfBase64">Conteúdo do PDF em base64 (ou nulo, se vier CSV).</param>
    public async Task<StatementPreviewDto> ExecuteAsync(Guid userId, string? csv, string? pdfBase64, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthException("Usuário não encontrado.");
        if (!user.IsRegistered) throw new DomainException("Conclua seu cadastro antes de continuar.");
        var classifier = new StatementClassifier(user.Name);
        var parsed = string.IsNullOrWhiteSpace(pdfBase64)
            ? BankStatementParser.Parse(csv ?? "")
            : BankStatementParser.ParsePdfText(pdf.Extract(DecodePdf(pdfBase64)), clock.UtcNow.Year);

        var min = parsed.Rows.Min(r => r.Date);
        var max = parsed.Rows.Max(r => r.Date);
        var existing = await transactions.ListRangeAsync(userId, min, max, ct);
        var history = await transactions.ListRangeAsync(userId, min.AddMonths(-12), max, ct);
        var visible = await categories.ListVisibleAsync(userId, ct);
        var names = visible.ToDictionary(c => c.Id, c => c.Name);
        var hasIncomeCategories = visible.Any(c => c.Type == CategoryType.Income);
        var hasExpenseCategories = visible.Any(c => c.Type == CategoryType.Expense);
        var categorizer = new StatementCategorizer(history, visible);

        // Já lançado = mesmo tipo, valor e dia (o extrato não traz outro identificador). Cada existente casa uma vez só.
        var taken = new HashSet<Guid>();
        var items = new List<StatementItemDto>();
        foreach (var row in parsed.Rows)
        {
            var type = row.IsIncome ? TransactionType.Income : TransactionType.Expense;
            var match = existing.FirstOrDefault(t => !taken.Contains(t.Id) && t.Type == type && t.Amount == row.Amount && t.Date == row.Date);
            if (match is not null) taken.Add(match.Id);
            var kind = classifier.Classify(row.Description);
            // Movimentações que não são gasto/receita não levam categoria; PIX de pessoa só se o usuário já tiver categorizado antes.
            var (catId, catName) = kind is StatementKind.OwnTransfer or StatementKind.CardInvoice or StatementKind.Investment
                ? (null, null)
                : categorizer.Suggest(row.Description, row.IsIncome, names, allowKeywords: kind != StatementKind.PersonPix);
            var needsAi = catId is null && kind is null && (row.IsIncome ? hasIncomeCategories : hasExpenseCategories);
            items.Add(new(row.Date, row.Description, row.Amount, type.ToString(), catId, catName, match is not null, kind, needsAi));
        }
        return new(items, parsed.SkippedLines, items.Count(i => i.Duplicate), parsed.Warning);
    }

    private static byte[] DecodePdf(string base64)
    {
        if (base64.Length > MaxPdfBytes * 4 / 3 + 16) throw new DomainException("O PDF é grande demais (máximo 10 MB).");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(base64); }
        catch (FormatException) { throw new DomainException("O PDF enviado é inválido."); }
        if (bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
            throw new DomainException("O arquivo enviado não é um PDF.");
        return bytes;
    }
}

/// <summary>Grava os itens que o usuário confirmou. Extrato é dinheiro que já saiu/entrou, então nascem pagos.</summary>
public sealed class ImportStatement(
    ITransactionRepository transactions, ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<StatementImportResult> ExecuteAsync(Guid userId, IReadOnlyList<StatementItemCommand>? items, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        if (items is null || items.Count == 0) throw new DomainException("Nenhum lançamento para importar.");
        if (items.Count > BankStatementParser.MaxRows) throw new DomainException($"Máximo de {BankStatementParser.MaxRows} lançamentos por importação.");

        var visible = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id);
        var created = new List<Transaction>(items.Count);
        foreach (var item in items)
        {
            var type = TransactionContext.ParseType(item.Type);
            if (item.CategoryId is { } id)
            {
                if (!visible.TryGetValue(id, out var cat)) throw new DomainException("Categoria inválida.");
                var expected = type == TransactionType.Income ? CategoryType.Income : CategoryType.Expense;
                if (cat.Type != expected) throw new DomainException($"A categoria \"{cat.Name}\" não serve para este tipo de lançamento.");
            }
            created.Add(Transaction.Create(userId, type, item.Description, item.Amount, item.Date, null,
                TransactionStatus.Paid, null, null, null, clock.UtcNow, item.CategoryId));
        }
        await transactions.AddRangeAsync(created, ct);
        await transactions.SaveChangesAsync(ct);
        return new(created.Count);
    }
}
