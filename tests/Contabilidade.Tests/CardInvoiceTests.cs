using Contabilidade.Application.Cards;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class CardInvoiceTests
{
    // Relógio fixo: 2026-12-15.
    private static CreateTransaction Tx(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
    private static GetCardInvoice Invoice(TestDb t) => new(t.Cards, t.Transactions, t.Categories, t.Users, t.Clock);

    private static async Task<(Guid User, Guid Card)> SetupAsync(TestDb t, int invoiceDay = 20, int? dueDay = 28)
    {
        var u = await t.AddRegisteredUserAsync();
        var c = await new CreateCard(t.Cards, t.Users, t.Clock).ExecuteAsync(u.Id, new("Nubank", 5000m, invoiceDay, dueDay), default);
        return (u.Id, c.Id);
    }

    private static Task BuyAsync(TestDb t, Guid user, Guid card, string desc, decimal amount, DateOnly date, int parcels = 1) =>
        Tx(t).ExecuteAsync(user, new("expense", desc, amount, date, null, null, null, card, parcels, null), default);

    [Fact]
    public async Task Fatura_do_mes_reune_as_compras_com_pagamento_naquele_mes()
    {
        using var t = new TestDb();
        var (u, c) = await SetupAsync(t);
        await BuyAsync(t, u, c, "Notebook", 900m, new DateOnly(2026, 11, 25), parcels: 3); // faturas: dez, jan, fev
        await BuyAsync(t, u, c, "Mercado", 100m, new DateOnly(2026, 12, 10));              // fatura de dez (antes do dia 20)

        var dec = await Invoice(t).ExecuteAsync(u, c, 2026, 12, default);
        Assert.Equal(2, dec!.Invoice!.Items.Count);
        Assert.Equal(400m, dec.Invoice.Total);
        Assert.Equal(new DateOnly(2026, 12, 20), dec.Invoice.ClosingDate);
        Assert.Equal(new DateOnly(2026, 12, 28), dec.Invoice.DueDate);
        Assert.Equal(20, dec.BestPurchaseDay);

        Assert.Null((await Invoice(t).ExecuteAsync(u, c, 2026, 6, default))!.Invoice);
    }

    [Fact]
    public async Task Status_segue_o_ciclo_e_o_pagamento()
    {
        using var t = new TestDb();
        var (u, c) = await SetupAsync(t);
        await BuyAsync(t, u, c, "Mercado", 100m, new DateOnly(2026, 12, 10));

        Assert.Equal("Open", (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Invoice!.Status);   // hoje 15 <= fecha 20
        await BuyAsync(t, u, c, "Antiga", 50m, new DateOnly(2026, 10, 5));                                 // fatura de out
        Assert.Equal("Overdue", (await Invoice(t).ExecuteAsync(u, c, 2026, 10, default))!.Invoice!.Status);

        await new PayCardInvoice(t.Cards, t.Transactions, t.Users).ExecuteAsync(u, c, 2026, 10, default);
        Assert.Equal("Paid", (await Invoice(t).ExecuteAsync(u, c, 2026, 10, default))!.Invoice!.Status);
        await Assert.ThrowsAsync<DomainException>(() =>
            new PayCardInvoice(t.Cards, t.Transactions, t.Users).ExecuteAsync(u, c, 2026, 10, default));
    }

    [Fact]
    public async Task Pagar_a_fatura_libera_o_limite_comprometido()
    {
        using var t = new TestDb();
        var (u, c) = await SetupAsync(t);
        await BuyAsync(t, u, c, "Mercado", 400m, new DateOnly(2026, 12, 10));
        Assert.Equal(400m, (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Card.Committed);

        await new PayCardInvoice(t.Cards, t.Transactions, t.Users).ExecuteAsync(u, c, 2026, 12, default);
        var card = (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Card;
        Assert.Equal(0m, card.Committed);
        Assert.Equal(5000m, card.Available);
    }

    [Fact]
    public async Task Editar_muda_descricao_e_categoria_da_compra_toda_e_o_valor_so_da_parcela()
    {
        using var t = new TestDb();
        var (u, c) = await SetupAsync(t);
        await BuyAsync(t, u, c, "Notebook", 900m, new DateOnly(2026, 11, 25), parcels: 3);
        var first = (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Invoice!.Items.Single();

        await new UpdateCardPurchase(t.Transactions, t.Categories, t.Users)
            .ExecuteAsync(u, first.Id, new("Notebook Dell", 350m, null, null), default);

        Assert.Equal("Notebook Dell", (await Invoice(t).ExecuteAsync(u, c, 2027, 1, default))!.Invoice!.Items.Single().Description);
        Assert.Equal(350m, (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Invoice!.Total);
        Assert.Equal(300m, (await Invoice(t).ExecuteAsync(u, c, 2027, 1, default))!.Invoice!.Total);
    }

    [Fact]
    public async Task Parcela_paga_nao_muda_de_valor_e_excluir_remove_todas_as_parcelas()
    {
        using var t = new TestDb();
        var (u, c) = await SetupAsync(t);
        await BuyAsync(t, u, c, "Notebook", 900m, new DateOnly(2026, 11, 25), parcels: 3);
        await new PayCardInvoice(t.Cards, t.Transactions, t.Users).ExecuteAsync(u, c, 2026, 12, default);
        var paid = (await Invoice(t).ExecuteAsync(u, c, 2026, 12, default))!.Invoice!.Items.Single();

        await Assert.ThrowsAsync<DomainException>(() =>
            new UpdateCardPurchase(t.Transactions, t.Categories, t.Users).ExecuteAsync(u, paid.Id, new("Notebook", 999m, null, null), default));

        await new DeleteCardPurchase(t.Transactions, t.Users).ExecuteAsync(u, paid.Id, default);
        foreach (var (y, m) in new[] { (2026, 12), (2027, 1), (2027, 2) })
            Assert.Null((await Invoice(t).ExecuteAsync(u, c, y, m, default))!.Invoice);
    }

    [Fact]
    public async Task Nao_mexe_em_cartao_ou_compra_de_outro_usuario()
    {
        using var t = new TestDb();
        var (a, ca) = await SetupAsync(t);
        var b = (await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35")).Id;
        await BuyAsync(t, a, ca, "Mercado", 100m, new DateOnly(2026, 12, 10));
        var item = (await Invoice(t).ExecuteAsync(a, ca, 2026, 12, default))!.Invoice!.Items.Single();

        Assert.Null(await Invoice(t).ExecuteAsync(b, ca, 2026, 12, default));
        Assert.False(await new PayCardInvoice(t.Cards, t.Transactions, t.Users).ExecuteAsync(b, ca, 2026, 12, default));
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteCardPurchase(t.Transactions, t.Users).ExecuteAsync(b, item.Id, default));
    }
}
