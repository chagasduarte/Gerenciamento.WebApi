using Contabilidade.Application.Cards;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class CardTests
{
    private static CreateCard Create(TestDb t) => new(t.Cards, t.Users, t.Clock);
    private static ListCards List(TestDb t) => new(t.Cards, t.Users, t.Transactions);

    [Fact]
    public async Task Guarda_bandeira_e_cor_e_atualiza()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        var c = await Create(t).ExecuteAsync(u.Id, new("Nubank", 5000m, 20, 28, "Visa", "#8a05be"), default);
        Assert.Equal("Visa", c.Brand);
        Assert.Equal("#8a05be", c.Color);

        var up = await new UpdateCard(t.Cards, t.Users, t.Transactions)
            .ExecuteAsync(u.Id, c.Id, new("Nubank Ultra", 8000m, 20, 28, "Mastercard", "#000000"), default);
        Assert.Equal("Mastercard", up!.Brand);
        Assert.Equal(8000m, up.Limit);
    }

    [Fact]
    public async Task Rejeita_cor_invalida_e_aceita_cartao_sem_bandeira_nem_cor()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, new("X", 100m, 5, null, null, "azul"), default));
        var c = await Create(t).ExecuteAsync(u.Id, new("Y", 100m, 5, null), default);
        Assert.Null(c.Brand);
        Assert.Null(c.Color);
    }

    [Fact]
    public async Task Limite_comprometido_soma_so_compras_nao_pagas_do_proprio_cartao()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var a = await Create(t).ExecuteAsync(u.Id, new("A", 1000m, 10, 20), default);
        var b = await Create(t).ExecuteAsync(u.Id, new("B", 1000m, 10, 20), default);
        var tx = new CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);

        await tx.ExecuteAsync(u.Id, new("expense", "Compra 1", 300m, new DateOnly(2026, 12, 5), "pending", null, null, a.Id, null, null), default);
        await tx.ExecuteAsync(u.Id, new("expense", "Compra 2", 150m, new DateOnly(2026, 12, 6), "pending", null, null, a.Id, null, null), default);
        await tx.ExecuteAsync(u.Id, new("expense", "Sem cartão", 999m, new DateOnly(2026, 12, 6), "pending", null, null, null, null, null), default);

        var cards = await List(t).ExecuteAsync(u.Id, default);
        var ca = cards.Single(c => c.Id == a.Id);
        Assert.Equal(450m, ca.Committed);
        Assert.Equal(550m, ca.Available);
        Assert.Equal(0m, cards.Single(c => c.Id == b.Id).Committed);
    }
}
