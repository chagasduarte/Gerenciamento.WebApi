using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Cards;

public sealed record CardDto(Guid Id, string Name, decimal Limit, int InvoiceDay, int? DueDay);

public sealed record SaveCardCommand(string Name, decimal Limit, int InvoiceDay, int? DueDay);

internal static class CardMapper
{
    public static CardDto ToDto(Card c) =>
        new(c.Id, c.Name, c.Limit, c.InvoiceDay, c.DueDay);

}

public sealed class ListCards(ICardRepository cards, IUserRepository users)
{
    public async Task<IReadOnlyList<CardDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        return (await cards.ListByUserAsync(userId, ct)).Select(CardMapper.ToDto).ToList();
    }
}

public sealed class CreateCard(ICardRepository cards, IUserRepository users, IClock clock)
{
    public async Task<CardDto> ExecuteAsync(Guid userId, SaveCardCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var card = Card.Create(userId, cmd.Name, cmd.Limit, cmd.InvoiceDay, cmd.DueDay, clock.UtcNow);
        await cards.AddAsync(card, ct);
        await cards.SaveChangesAsync(ct);
        return CardMapper.ToDto(card);
    }
}

public sealed class UpdateCard(ICardRepository cards, IUserRepository users)
{
    /// <returns>null se o cartão não existe ou não pertence ao usuário.</returns>
    public async Task<CardDto?> ExecuteAsync(Guid userId, Guid cardId, SaveCardCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var card = await cards.GetAsync(cardId, userId, ct);
        if (card is null) return null;
        card.Update(cmd.Name, cmd.Limit, cmd.InvoiceDay, cmd.DueDay);
        await cards.SaveChangesAsync(ct);
        return CardMapper.ToDto(card);
    }
}
