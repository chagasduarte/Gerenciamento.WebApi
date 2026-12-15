using Contabilidade.Application.Reports;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class ReportTests
{
    private static GetReportTransactions Report(TestDb t) => new(t.Transactions, t.Categories, t.Users);
    private static CreateTransaction Tx(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);

    [Fact]
    public async Task Traz_so_o_intervalo_pedido_com_categoria_e_subcategoria()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var food = (await t.Categories.ListVisibleAsync(u.Id, default)).First(c => c.Name == "Alimentação");
        var sub = (await t.Categories.ListSubcategoriesVisibleAsync(u.Id, default)).First(s => s.CategoryId == food.Id);

        await Tx(t).ExecuteAsync(u.Id, new("expense", "Mercado", 100m, new DateOnly(2026, 3, 10), "paid", food.Id, sub.Id, null, null, null), default);
        await Tx(t).ExecuteAsync(u.Id, new("expense", "Fora do período", 50m, new DateOnly(2026, 6, 1), "paid", null, null, null, null, null), default);
        await Tx(t).ExecuteAsync(u.Id, new("income", "Salário", 3000m, new DateOnly(2026, 3, 31), "pending", null, null, null, null, null), default);

        var items = await Report(t).ExecuteAsync(u.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), default);

        Assert.Equal(2, items.Count);
        Assert.Equal("Salário", items[0].Description); // mais recente primeiro; as duas pontas entram
        var market = items.Single(i => i.Description == "Mercado");
        Assert.Equal("Alimentação", market.Category);
        Assert.Equal(sub.Name, market.Subcategory);
        Assert.False(market.IsCard);
    }

    [Fact]
    public async Task Compra_no_cartao_conta_na_data_da_fatura()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = await new Contabilidade.Application.Cards.CreateCard(t.Cards, t.Users, t.Clock)
            .ExecuteAsync(u.Id, new("Cartão X", 1000m, 10, 20), default);
        // Compra no dia 25/03 (depois do fechamento no dia 10): a fatura vence em abril.
        await Tx(t).ExecuteAsync(u.Id, new("expense", "Notebook", 500m, new DateOnly(2026, 3, 25), "pending", null, null, card.Id, null, null), default);

        var march = await Report(t).ExecuteAsync(u.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), default);
        var april = await Report(t).ExecuteAsync(u.Id, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30), default);

        Assert.Empty(march);
        var item = Assert.Single(april);
        Assert.True(item.IsCard);
        Assert.Equal(new DateOnly(2026, 4, 10), item.Date);
    }

    [Fact]
    public async Task Intervalo_invalido_e_isolamento_entre_usuarios()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync();
        var b = await t.AddRegisteredUserAsync("outra@example.com", "111.444.777-35");
        await Tx(t).ExecuteAsync(a.Id, new("expense", "Meu", 10m, new DateOnly(2026, 3, 10), "paid", null, null, null, null, null), default);

        await Assert.ThrowsAsync<DomainException>(() => Report(t).ExecuteAsync(a.Id, new DateOnly(2026, 4, 1), new DateOnly(2026, 3, 1), default));
        await Assert.ThrowsAsync<DomainException>(() => Report(t).ExecuteAsync(a.Id, new DateOnly(2000, 1, 1), new DateOnly(2026, 1, 1), default));
        Assert.Empty(await Report(t).ExecuteAsync(b.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), default));
    }
}
