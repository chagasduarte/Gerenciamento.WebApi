using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Cards;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Imports;

/// <param name="CardId">Cartão escolhido (ou sugerido pelo servidor); nulo se o usuário ainda precisa escolher.</param>
/// <param name="InvoiceMonth">Primeiro dia do mês da fatura (o mês do fechamento, como as faturas do sistema).</param>
/// <param name="SuggestPaid">O vencimento já passou: provavelmente a fatura já foi paga.</param>
public sealed record InvoiceInfoDto(
    Guid? CardId, string? CardName, DateOnly DueDate, DateOnly InvoiceMonth, decimal? InvoiceTotal, decimal ExpensesTotal,
    int IgnoredCredits, decimal IgnoredCreditsTotal, bool SuggestPaid);

/// <summary>A compra no cartão de uma linha da fatura: o cartão, o mês da fatura em que ela aparece e a parcela.</summary>
public sealed record CardPurchase(Guid CardId, DateOnly InvoiceMonth, int? InstallmentNumber, int? InstallmentTotal, bool InvoicePaid);

internal static class InvoicePlan
{
    /// <summary>
    /// Mês (dia 1) a que a fatura pertence no sistema. Vale a convenção do cartão cadastrado: o mês cujo vencimento
    /// (pelo fechamento e vencimento do cartão) cai no vencimento impresso na fatura. Com o cartão "fecha dia 1, vence
    /// dia 7", a fatura que vence em 07/12 é a de dezembro, mesmo que o PDF feche em 30/11. Sem cartão (ou sem bater),
    /// vale o mês do fechamento do PDF; por último, o mês anterior ao vencimento.
    /// </summary>
    public static DateOnly ResolveMonth(ParsedInvoice invoice, Card? card)
    {
        var dueMonth = new DateOnly(invoice.DueDate.Year, invoice.DueDate.Month, 1);
        if (card is not null)
            foreach (var month in new[] { dueMonth, dueMonth.AddMonths(-1) })
                if (InvoiceRules.Dates(card, month.Year, month.Month).Due == invoice.DueDate) return month;
        if (invoice.ClosingDate is { } closing) return new DateOnly(closing.Year, closing.Month, 1);
        return dueMonth.AddMonths(-1);
    }

    /// <summary>Dia que o sistema usa como "data da fatura" das compras: o dia de fechamento do cartão naquele mês.</summary>
    public static DateOnly PaymentDay(Card card, DateOnly month) =>
        new(month.Year, month.Month, Math.Min(card.InvoiceDay, DateTime.DaysInMonth(month.Year, month.Month)));

    /// <summary>
    /// Compra à vista: 1 lançamento. Parcelada: todas as parcelas, a partir da 1ª. Se a fatura traz a parcela 3 de 6,
    /// a 1ª caiu duas faturas antes e a 6ª cai três depois. Parcelas de faturas anteriores já foram cobradas (pagas);
    /// a desta fatura segue o que o usuário disse; as futuras ficam pendentes.
    /// </summary>
    public static IReadOnlyList<Transaction> Build(
        Guid userId, StatementItemCommand item, CardPurchase purchase, Card card, Guid? categoryId, DateTime now)
    {
        if ((purchase.InstallmentNumber is null) != (purchase.InstallmentTotal is null))
            throw new DomainException("Parcela inválida.");
        var total = purchase.InstallmentTotal ?? 1;
        var number = purchase.InstallmentNumber ?? 1;
        if (total is < 1 or > 72 || number < 1 || number > total) throw new DomainException("Parcela inválida.");

        var anchor = new DateOnly(purchase.InvoiceMonth.Year, purchase.InvoiceMonth.Month, 1);
        var group = total > 1 ? Guid.NewGuid() : (Guid?)null;
        var list = new List<Transaction>(total);
        for (var i = 1; i <= total; i++)
        {
            var month = anchor.AddMonths(i - number);
            var status = month < anchor || (month == anchor && purchase.InvoicePaid) ? TransactionStatus.Paid : TransactionStatus.Pending;
            list.Add(Transaction.Create(
                userId, TransactionType.Expense, item.Description, item.Amount,
                CreateTransaction.AddMonthsClamped(item.Date, i - 1), PaymentDay(card, month), status, card.Id,
                group is null ? null : new Installment(group.Value, i, total), null, now, categoryId));
        }
        return list;
    }
}

/// <summary>Prévia de uma fatura de cartão: só as despesas, com as parcelas, a categoria sugerida e as duplicatas desmarcadas.</summary>
public sealed class PreviewCardInvoice(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IClock clock)
{
    private const decimal InstallmentTolerance = 0.05m;

    public async Task<StatementPreviewDto> ExecuteAsync(Guid userId, string pdfText, Guid? cardId, CancellationToken ct)
    {
        var invoice = InvoiceStatementParser.Parse(pdfText);
        var userCards = await cards.ListByUserAsync(userId, ct);
        var card = cardId is { } id
            ? userCards.FirstOrDefault(c => c.Id == id) ?? throw new DomainException("Cartão não encontrado.")
            : SuggestCard(userCards);
        var month = InvoicePlan.ResolveMonth(invoice, card);

        var visible = await categories.ListVisibleAsync(userId, ct);
        var names = visible.ToDictionary(c => c.Id, c => c.Name);
        var hasExpenseCategories = visible.Any(c => c.Type == CategoryType.Expense);
        var min = invoice.Lines.Min(l => l.PurchaseDate);
        var max = invoice.Lines.Max(l => l.PurchaseDate);
        var history = await transactions.ListRangeAsync(userId, min.AddMonths(-12), max.AddMonths(1), ct);
        var categorizer = new StatementCategorizer(history, visible);

        // Já lançado: no cartão escolhido (mesma fatura) ou à mão, sem cartão, no mesmo dia.
        var onCard = card is null ? new List<Transaction>() : await transactions.ListCardInvoiceAsync(userId, card.Id, month, month.AddMonths(1).AddDays(-1), ct);
        var withoutCard = history.Where(t => t.CardId is null && t.Type == TransactionType.Expense).ToList();
        var taken = new HashSet<Guid>();

        var items = new List<StatementItemDto>();
        foreach (var line in invoice.Lines)
        {
            var key = StatementCategorizer.DescriptionKey(line.Description);
            var match = FindExisting(line, key, onCard, withoutCard, taken);
            if (match is not null) taken.Add(match.Id);
            var (catId, catName) = categorizer.Suggest(line.Description, false, names);
            items.Add(new(line.PurchaseDate, line.Description, line.Amount, TransactionType.Expense.ToString(), catId, catName,
                match is not null, null, catId is null && hasExpenseCategories, line.InstallmentNumber, line.InstallmentTotal, line.CardEnding));
        }

        var today = DateOnly.FromDateTime(clock.UtcNow);
        var info = new InvoiceInfoDto(card?.Id, card?.Name, invoice.DueDate, month, invoice.InvoiceTotal, invoice.Lines.Sum(l => l.Amount),
            invoice.IgnoredCredits, invoice.IgnoredCreditsTotal, invoice.DueDate < today);

        var warning = invoice.Warning;
        if (invoice.HasOtherCredits)
            warning = (warning is null ? "" : warning + " ") +
                $"A fatura tem créditos além do pagamento anterior (estornos, por exemplo): R$ {invoice.IgnoredCreditsTotal:N2} no total. Eles não foram importados; só as despesas.";
        return new(items, 0, items.Count(i => i.Duplicate), warning, info);
    }

    /// <summary>Um único cartão com "inter" no nome; senão, o único cartão do usuário. Em dúvida, ele escolhe.</summary>
    private static Card? SuggestCard(List<Card> userCards)
    {
        var inter = userCards.Where(c => CategoryMapper.SortKey(c.Name).Contains("inter")).ToList();
        if (inter.Count == 1) return inter[0];
        return userCards.Count == 1 ? userCards[0] : null;
    }

    private static Transaction? FindExisting(
        InvoiceLine line, string key, List<Transaction> onCard, List<Transaction> withoutCard, HashSet<Guid> taken)
    {
        bool SameKey(Transaction t)
        {
            var other = StatementCategorizer.DescriptionKey(t.Description);
            return other.Length > 0 && key.Length > 0 && (other == key || (Math.Min(other.Length, key.Length) >= 4 && (other.StartsWith(key) || key.StartsWith(other))));
        }

        if (line.InstallmentTotal is { } total)
        {
            // Parcela N de T: a mesma compra, no mesmo cartão e na mesma fatura (o centavo de diferença é arredondamento).
            return onCard.FirstOrDefault(t => !taken.Contains(t.Id) && t.InstallmentNumber == line.InstallmentNumber && t.InstallmentTotal == total
                && Math.Abs(t.Amount - line.Amount) <= InstallmentTolerance && SameKey(t));
        }
        return onCard.FirstOrDefault(t => !taken.Contains(t.Id) && t.InstallmentNumber is null && t.Date == line.PurchaseDate
                && t.Amount == line.Amount && SameKey(t))
            ?? withoutCard.FirstOrDefault(t => !taken.Contains(t.Id) && t.Date == line.PurchaseDate && t.Amount == line.Amount && SameKey(t));
    }
}
