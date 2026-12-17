using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Cards;

public sealed record CardDto(
    Guid Id, string Name, decimal Limit, int InvoiceDay, int? DueDay,
    string? Brand, string? Color, decimal Committed, decimal Available);

public sealed record SaveCardCommand(string Name, decimal Limit, int InvoiceDay, int? DueDay, string? Brand = null, string? Color = null);

internal static class CardMapper
{
    /// <summary>Comprometido = compras no cartão ainda não pagas; disponível nunca fica negativo.</summary>
    public static CardDto ToDto(Card c, decimal committed = 0m) =>
        new(c.Id, c.Name, c.Limit, c.InvoiceDay, c.DueDay, c.Brand, c.Color,
            decimal.Round(committed, 2), Math.Max(0m, decimal.Round(c.Limit - committed, 2)));

}

public sealed class ListCards(ICardRepository cards, IUserRepository users, ITransactionRepository transactions)
{
    public async Task<IReadOnlyList<CardDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var committed = await transactions.CommittedByCardAsync(userId, ct);
        return (await cards.ListByUserAsync(userId, ct))
            .Select(c => CardMapper.ToDto(c, committed.GetValueOrDefault(c.Id))).ToList();
    }
}

public sealed class CreateCard(ICardRepository cards, IUserRepository users, IClock clock)
{
    public async Task<CardDto> ExecuteAsync(Guid userId, SaveCardCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var card = Card.Create(userId, cmd.Name, cmd.Limit, cmd.InvoiceDay, cmd.DueDay, clock.UtcNow, cmd.Brand, cmd.Color);
        await cards.AddAsync(card, ct);
        await cards.SaveChangesAsync(ct);
        return CardMapper.ToDto(card);
    }
}

public sealed class UpdateCard(ICardRepository cards, IUserRepository users, ITransactionRepository transactions)
{
    /// <returns>null se o cartão não existe ou não pertence ao usuário.</returns>
    public async Task<CardDto?> ExecuteAsync(Guid userId, Guid cardId, SaveCardCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var card = await cards.GetAsync(cardId, userId, ct);
        if (card is null) return null;
        card.Update(cmd.Name, cmd.Limit, cmd.InvoiceDay, cmd.DueDay, cmd.Brand, cmd.Color);
        await cards.SaveChangesAsync(ct);
        var committed = await transactions.CommittedByCardAsync(userId, ct);
        return CardMapper.ToDto(card, committed.GetValueOrDefault(card.Id));
    }
}
