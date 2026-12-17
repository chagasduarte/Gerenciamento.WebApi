using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Cards;

public sealed record InvoiceItemDto(
    Guid Id, string Description, DateOnly PurchaseDate, int? InstallmentNumber, int? InstallmentTotal,
    decimal Amount, string Status, Guid? CategoryId, Guid? SubcategoryId,
    string? Category, string? Subcategory, string? CategoryColor, string? CategoryIcon);

/// <param name="Status">Open, Closed, Paid ou Overdue.</param>
public sealed record InvoiceDto(
    int Year, int Month, string Status, decimal Total, DateOnly ClosingDate, DateOnly DueDate,
    IReadOnlyList<InvoiceItemDto> Items);

/// <param name="Invoice">Nulo quando o cartão não tem compras com fatura neste mês.</param>
public sealed record CardInvoiceDto(CardDto Card, int BestPurchaseDay, InvoiceDto? Invoice);

public sealed record UpdatePurchaseCommand(
    string Description, decimal Amount, Guid? CategoryId, Guid? SubcategoryId);

internal static class InvoiceRules
{
    /// <summary>A fatura de um mês reúne as compras no cartão cuja data de pagamento cai nele.</summary>
    public static (DateOnly From, DateOnly To) Range(int year, int month)
    {
        if (year is < 2000 or > 2100) throw new DomainException("Ano inválido.");
        if (month is < 1 or > 12) throw new DomainException("Mês inválido.");
        var from = new DateOnly(year, month, 1);
        return (from, from.AddMonths(1).AddDays(-1));
    }

    static DateOnly Clamp(int year, int month, int day) =>
        new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    /// <summary>Fechamento no dia da fatura; vencimento no dia de vencimento (no mês seguinte se vier antes do fechamento).</summary>
    public static (DateOnly Closing, DateOnly Due) Dates(Card card, int year, int month)
    {
        var closing = Clamp(year, month, card.InvoiceDay);
        if (card.DueDay is not { } due) return (closing, closing);
        var dueDate = Clamp(year, month, due);
        if (due < card.InvoiceDay)
        {
            var next = new DateOnly(year, month, 1).AddMonths(1);
            dueDate = Clamp(next.Year, next.Month, due);
        }
        return (closing, dueDate);
    }

    public static string Status(IReadOnlyCollection<Transaction> items, DateOnly closing, DateOnly due, DateOnly today)
    {
        if (items.All(t => t.Status == TransactionStatus.Paid)) return "Paid";
        if (today <= closing) return "Open";
        return today <= due ? "Closed" : "Overdue";
    }
}

public sealed class GetCardInvoice(
    ICardRepository cards, ITransactionRepository transactions, ICategoryRepository categories,
    IUserRepository users, IClock clock)
{
    public async Task<CardInvoiceDto?> ExecuteAsync(Guid userId, Guid cardId, int year, int month, CancellationToken ct)
    {
        var (from, to) = InvoiceRules.Range(year, month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var card = await cards.GetAsync(cardId, userId, ct);
        if (card is null) return null;

        var committed = await transactions.CommittedByCardAsync(userId, ct);
        var cardDto = CardMapper.ToDto(card, committed.GetValueOrDefault(card.Id));

        var items = await transactions.ListCardInvoiceAsync(userId, cardId, from, to, ct);
        if (items.Count == 0) return new CardInvoiceDto(cardDto, card.InvoiceDay, null);

        var cats = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id);
        var subs = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id);
        var (closing, due) = InvoiceRules.Dates(card, year, month);
        var today = DateOnly.FromDateTime(clock.UtcNow);

        var dtos = items.OrderBy(t => t.Date).ThenBy(t => t.CreatedAt).Select(t =>
        {
            cats.TryGetValue(t.CategoryId ?? Guid.Empty, out var c);
            subs.TryGetValue(t.SubcategoryId ?? Guid.Empty, out var s);
            return new InvoiceItemDto(t.Id, t.Description, t.Date, t.InstallmentNumber, t.InstallmentTotal,
                t.Amount, t.Status.ToString(), t.CategoryId, t.SubcategoryId, c?.Name, s?.Name, c?.Color, c?.Icon);
        }).ToList();

        return new CardInvoiceDto(cardDto, card.InvoiceDay, new InvoiceDto(
            year, month, InvoiceRules.Status(items, closing, due, today), items.Sum(t => t.Amount), closing, due, dtos));
    }
}

public sealed class PayCardInvoice(ICardRepository cards, ITransactionRepository transactions, IUserRepository users)
{
    /// <returns>false se o cartão não existe; lança se não há nada a pagar.</returns>
    public async Task<bool> ExecuteAsync(Guid userId, Guid cardId, int year, int month, CancellationToken ct)
    {
        var (from, to) = InvoiceRules.Range(year, month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        if (await cards.GetAsync(cardId, userId, ct) is null) return false;

        var pending = (await transactions.ListCardInvoiceAsync(userId, cardId, from, to, ct))
            .Where(t => t.Status == TransactionStatus.Pending).ToList();
        if (pending.Count == 0) throw new DomainException("Esta fatura não tem valores a pagar.");
        foreach (var t in pending) t.SettleFromInvoice();
        await transactions.SaveChangesAsync(ct);
        return true;
    }
}

public sealed class UpdateCardPurchase(
    ITransactionRepository transactions, ICategoryRepository categories, IUserRepository users)
{
    /// <summary>Descrição e categoria valem para a compra inteira; o valor, só para esta parcela.</summary>
    public async Task ExecuteAsync(Guid userId, Guid transactionId, UpdatePurchaseCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await transactions.GetAsync(transactionId, userId, ct)
            ?? throw new NotFoundException("Compra não encontrada.");
        if (tx.CardId is null) throw new DomainException("Só compras no cartão são alteradas pela fatura.");
        await new CategoryCheck(categories).ValidateAsync(userId, cmd.CategoryId, cmd.SubcategoryId, ct);

        tx.ChangeCardAmount(cmd.Amount);
        foreach (var part in await transactions.ListPurchaseAsync(userId, tx, ct))
        {
            part.Describe(cmd.Description);
            part.SetCategory(cmd.CategoryId, cmd.SubcategoryId);
        }
        await transactions.SaveChangesAsync(ct);
    }
}

public sealed class DeleteCardPurchase(ITransactionRepository transactions, IUserRepository users)
{
    /// <summary>Exclui a compra inteira, com todas as parcelas (inclusive as já pagas).</summary>
    public async Task ExecuteAsync(Guid userId, Guid transactionId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await transactions.GetAsync(transactionId, userId, ct)
            ?? throw new NotFoundException("Compra não encontrada.");
        if (tx.CardId is null) throw new DomainException("Só compras no cartão são excluídas pela fatura.");
        foreach (var part in await transactions.ListPurchaseAsync(userId, tx, ct)) transactions.Remove(part);
        await transactions.SaveChangesAsync(ct);
    }
}

internal sealed class CategoryCheck(ICategoryRepository categories)
{
    public async Task ValidateAsync(Guid userId, Guid? categoryId, Guid? subcategoryId, CancellationToken ct)
    {
        if (categoryId is null)
        {
            if (subcategoryId is not null) throw new DomainException("Informe a categoria da subcategoria.");
            return;
        }
        var cat = await categories.GetCategoryAsync(categoryId.Value, ct);
        if (cat is null || (cat.UserId is not null && cat.UserId != userId)) throw new DomainException("Categoria inválida.");
        if (subcategoryId is null) return;
        var sub = await categories.GetSubcategoryAsync(subcategoryId.Value, ct);
        if (sub is null || sub.CategoryId != categoryId || (sub.UserId is not null && sub.UserId != userId))
            throw new DomainException("Subcategoria inválida para esta categoria.");
    }
}
