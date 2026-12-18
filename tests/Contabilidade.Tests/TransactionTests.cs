using Contabilidade.Application.Cards;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class TransactionTests
{
    private static CreateTransaction Create(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
    private static ListMonthTransactions List(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, new RecurrenceWindow(t.Transactions, t.Clock), t.Clock);
    private static CreateTransactionCommand Cmd(string type = "expense", string desc = "Mercado", decimal amount = 100m,
        string date = "2026-12-10", string? status = null, Guid? cat = null, Guid? sub = null, Guid? card = null,
        int? n = null, decimal? each = null) =>
        new(type, desc, amount, DateOnly.Parse(date), status, cat, sub, card, n, each);

    private static async Task<Guid> AddCardAsync(TestDb t, Guid userId, int invoiceDay = 25)
    {
        var dto = await new CreateCard(t.Cards, t.Users, t.Clock)
            .ExecuteAsync(userId, new SaveCardCommand("Inter", 5000m, invoiceDay, 10), default);
        return dto.Id;
    }

    [Fact]
    public async Task A_vista_respeita_a_situacao_e_entra_nos_totais_do_mes()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Create(t).ExecuteAsync(u.Id, Cmd("income", "Salário", 5000m, status: "paid"), default);
        await Create(t).ExecuteAsync(u.Id, Cmd("expense", "Luz", 200m, status: "pending"), default);
        await Create(t).ExecuteAsync(u.Id, Cmd("expense", "Mercado", 300m, status: "paid"), default);
        await Create(t).ExecuteAsync(u.Id, Cmd("expense", "Outro mês", 999m, date: "2027-01-05"), default);

        var r = await List(t).ExecuteAsync(u.Id, 2026, 12, default);

        Assert.Equal(3, r.Items.Count);
        Assert.Equal(5000m, r.Totals.Income);
        Assert.Equal(500m, r.Totals.Expense);
        Assert.Equal(300m, r.Totals.ExpensePaid);
        Assert.Equal(200m, r.Totals.ExpensePending);
        Assert.Equal(1, r.Totals.PendingCount);
    }

    [Fact]
    public async Task Parcelado_gera_uma_parcela_por_mes_no_mesmo_dia_com_ajuste_de_fim_de_mes()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        var parcelas = await Create(t).ExecuteAsync(u.Id, Cmd(amount: 300m, date: "2026-11-30", n: 3, each: 100m), default);

        Assert.Equal(3, parcelas.Count);
        Assert.Equal(["2026-11-30", "2026-12-30", "2027-01-30"], parcelas.Select(p => p.Date.ToString("yyyy-MM-dd")));
        Assert.Equal(["Pending"], parcelas.Select(p => p.Status).Distinct());
        Assert.Equal([1, 2, 3], parcelas.Select(p => p.InstallmentNumber!.Value));
        Assert.Single(parcelas.Select(p => p.InstallmentGroupId).Distinct());
        var fev = await Create(t).ExecuteAsync(u.Id, Cmd(amount: 200m, date: "2027-01-31", n: 2), default);
        Assert.Equal(new DateOnly(2027, 2, 28), fev[1].Date);
    }

    [Fact]
    public async Task Valor_da_parcela_que_nao_confere_com_o_total_e_recusado()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            Create(t).ExecuteAsync(u.Id, Cmd(amount: 300m, n: 3, each: 150m), default));
    }

    [Fact]
    public async Task Compra_no_cartao_cai_na_fatura_do_mes_seguinte_a_partir_do_dia_de_fechamento_e_e_somente_leitura()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = await AddCardAsync(t, u.Id, invoiceDay: 25);

        await Create(t).ExecuteAsync(u.Id, Cmd("expense", "Antes", 50m, date: "2026-12-10", card: card), default);   // fatura 25/12
        await Create(t).ExecuteAsync(u.Id, Cmd("expense", "Depois", 70m, date: "2026-12-28", card: card), default);  // fatura 25/01

        var dez = await List(t).ExecuteAsync(u.Id, 2026, 12, default);
        var jan = await List(t).ExecuteAsync(u.Id, 2027, 1, default);

        Assert.Equal("Antes", dez.Items.Single().Description);
        Assert.Equal("Inter", dez.Items.Single().CardName);
        Assert.True(dez.Items.Single().IsReadOnly);
        Assert.Equal(50m, dez.Totals.Card);
        Assert.Equal(50m, dez.Totals.CardPending);
        Assert.Equal("Depois", jan.Items.Single().Description);
    }

    [Fact]
    public async Task Entrada_nao_pode_ser_parcelada_nem_ir_para_o_cartao()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = await AddCardAsync(t, u.Id);
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("income", n: 2), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("income", card: card), default));
    }

    [Fact]
    public async Task Cartao_de_outro_usuario_e_categoria_invalida_sao_recusados()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@example.com", "529.982.247-25");
        var b = await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35");
        var cardB = await AddCardAsync(t, b.Id);
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(a.Id, Cmd(card: cardB), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(a.Id, Cmd(cat: Guid.NewGuid()), default));
    }

    [Fact]
    public async Task Categoria_e_subcategoria_padrao_sao_aceitas_e_aparecem_no_rotulo()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var cats = await t.Categories.ListVisibleAsync(u.Id, default);
        var food = cats.Single(c => c.Name == "Alimentação");
        var sub = (await t.Categories.ListSubcategoriesVisibleAsync(u.Id, default)).First(s => s.CategoryId == food.Id);

        await Create(t).ExecuteAsync(u.Id, Cmd(cat: food.Id), default);
        await Create(t).ExecuteAsync(u.Id, Cmd(desc: "Feira", cat: food.Id, sub: sub.Id), default);
        // subcategoria de outra categoria
        var other = cats.First(c => c.Id != food.Id);
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd(cat: other.Id, sub: sub.Id), default));

        var items = (await List(t).ExecuteAsync(u.Id, 2026, 12, default)).Items;
        Assert.Contains(items, i => i.Description == "Mercado" && i.Category == "Alimentação");
        Assert.Contains(items, i => i.Description == "Feira" && i.Category == sub.Name);
    }

    [Fact]
    public async Task Edita_baixa_e_exclui_somente_lancamentos_do_proprio_usuario_e_nao_de_cartao()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@example.com", "529.982.247-25");
        var b = await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35");
        var card = await AddCardAsync(t, a.Id);
        var tx = (await Create(t).ExecuteAsync(a.Id, Cmd(), default)).Single();
        var cardTx = (await Create(t).ExecuteAsync(a.Id, Cmd(card: card), default)).Single();

        var update = new UpdateTransaction(t.Transactions, t.Categories, t.Cards, t.Users);
        var settle = new SettleTransaction(t.Transactions, t.Categories, t.Cards, t.Users, new RecurrenceWindow(t.Transactions, t.Clock), t.Clock, t.Goals, new Contabilidade.Application.Goals.GoalCollection(t.Transactions, t.Clock));
        var delete = new DeleteTransaction(t.Transactions, t.Categories, t.Cards, t.Users);

        await update.ExecuteAsync(a.Id, tx.Id, new("income", "Reembolso", 80m, new DateOnly(2026, 12, 20), "paid", null, null), default);
        var edited = (await List(t).ExecuteAsync(a.Id, 2026, 12, default)).Items.Single(i => i.Id == tx.Id);
        Assert.Equal(("Income", "Reembolso", 80m, "Paid"), (edited.Type, edited.Description, edited.Amount, edited.Status));

        await Assert.ThrowsAsync<NotFoundException>(() => settle.ExecuteAsync(b.Id, tx.Id, null, default));
        await Assert.ThrowsAsync<NotFoundException>(() => delete.ExecuteAsync(b.Id, tx.Id, default));
        await Assert.ThrowsAsync<DomainException>(() => settle.ExecuteAsync(a.Id, cardTx.Id, null, default));
        await Assert.ThrowsAsync<DomainException>(() => delete.ExecuteAsync(a.Id, cardTx.Id, default));

        var pending = (await Create(t).ExecuteAsync(a.Id, Cmd(desc: "Água"), default)).Single();
        await settle.ExecuteAsync(a.Id, pending.Id, null, default);
        Assert.Equal("Paid", (await List(t).ExecuteAsync(a.Id, 2026, 12, default)).Items.Single(i => i.Id == pending.Id).Status);

        await delete.ExecuteAsync(a.Id, tx.Id, default);
        Assert.DoesNotContain(tx.Id, (await List(t).ExecuteAsync(a.Id, 2026, 12, default)).Items.Select(i => i.Id));
    }

    private static SettleTransaction Settle(TestDb t) =>
        new(t.Transactions, t.Categories, t.Cards, t.Users, new RecurrenceWindow(t.Transactions, t.Clock), t.Clock, t.Goals, new Contabilidade.Application.Goals.GoalCollection(t.Transactions, t.Clock));

    [Fact]
    public async Task Baixa_com_valor_real_guarda_o_programado_e_baixa_normal_nao()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var luz = (await Create(t).ExecuteAsync(u, Cmd(desc: "Conta de luz", amount: 300m, status: "pending"), default)).Single();
        var agua = (await Create(t).ExecuteAsync(u, Cmd(desc: "Água", amount: 100m, status: "pending"), default)).Single();
        var gas = (await Create(t).ExecuteAsync(u, Cmd(desc: "Gás", amount: 80m, status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, luz.Id, 288m, default);
        await Settle(t).ExecuteAsync(u, agua.Id, null, default);
        await Settle(t).ExecuteAsync(u, gas.Id, 80m, default); // igual ao programado: nada a registrar

        var items = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items;
        var l = items.Single(i => i.Id == luz.Id);
        Assert.Equal(("Paid", 288m, (decimal?)300m), (l.Status, l.Amount, l.PlannedAmount));
        Assert.Null(items.Single(i => i.Id == agua.Id).PlannedAmount);
        Assert.Null(items.Single(i => i.Id == gas.Id).PlannedAmount);
    }

    [Fact]
    public async Task Baixa_rejeita_valor_invalido_e_nao_altera_lancamento_ja_pago()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var tx = (await Create(t).ExecuteAsync(u, Cmd(desc: "Luz", amount: 300m, status: "pending"), default)).Single();

        await Assert.ThrowsAsync<DomainException>(() => Settle(t).ExecuteAsync(u, tx.Id, 0m, default));
        await Settle(t).ExecuteAsync(u, tx.Id, 288m, default);
        await Settle(t).ExecuteAsync(u, tx.Id, 100m, default); // já pago: o valor informado não vale

        var l = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == tx.Id);
        Assert.Equal((288m, (decimal?)300m), (l.Amount, l.PlannedAmount));
    }
}
