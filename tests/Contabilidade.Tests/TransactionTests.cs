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

        var update = new UpdateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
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
    public async Task Pagamento_parcial_paga_so_o_informado_e_deixa_o_restante_pendente()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var cat = Contabilidade.Domain.Categories.SystemCatalog.CategoryId(3); // Transporte
        var gasolina = (await Create(t).ExecuteAsync(u, Cmd(desc: "Gasolina", amount: 800m, date: "2026-12-20", status: "pending", cat: cat), default)).Single();

        await Settle(t).ExecuteAsync(u, gasolina.Id, 300m, leaveRemainderPending: true, paymentDate: null, ct: default);

        var items = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Where(i => i.Description == "Gasolina").OrderBy(i => i.Status).ToList();
        Assert.Equal(2, items.Count);
        var paga = items.Single(i => i.Status == "Paid");
        var resto = items.Single(i => i.Status == "Pending");
        Assert.Equal((300m, (decimal?)null), (paga.Amount, paga.PlannedAmount));   // sem nota de "economia"
        Assert.Equal(gasolina.Id, paga.Id);
        Assert.Equal(500m, resto.Amount);
        Assert.Equal((paga.Date, paga.CategoryId, resto.IsRecurring), (resto.Date, cat, false));
        Assert.Equal(800m, items.Sum(i => i.Amount));                               // o total do mês não muda
    }

    [Fact]
    public async Task Pagamento_parcial_vale_tambem_para_receitas()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var freela = (await Create(t).ExecuteAsync(u, Cmd("income", "Freela", 5000m, status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, freela.Id, 3000m, leaveRemainderPending: true, paymentDate: null, ct: default);

        var items = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Where(i => i.Description == "Freela").ToList();
        Assert.Equal([("Paid", 3000m), ("Pending", 2000m)], items.OrderBy(i => i.Status).Select(i => (i.Status, i.Amount)));
    }

    [Fact]
    public async Task Sem_a_opcao_ou_com_valor_que_nao_e_menor_nao_divide_nada()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var semOpcao = (await Create(t).ExecuteAsync(u, Cmd(desc: "Luz", amount: 300m, status: "pending"), default)).Single();
        var igual = (await Create(t).ExecuteAsync(u, Cmd(desc: "Água", amount: 100m, status: "pending"), default)).Single();
        var maior = (await Create(t).ExecuteAsync(u, Cmd(desc: "Gás", amount: 80m, status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, semOpcao.Id, 288m, leaveRemainderPending: false, paymentDate: null, ct: default); // comportamento de sempre: economia
        await Settle(t).ExecuteAsync(u, igual.Id, 100m, leaveRemainderPending: true, paymentDate: null, ct: default);
        await Settle(t).ExecuteAsync(u, maior.Id, 95m, leaveRemainderPending: true, paymentDate: null, ct: default);

        var items = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items;
        Assert.Equal(3, items.Count);                                    // nenhum pendente novo
        Assert.All(items, i => Assert.Equal("Paid", i.Status));
        Assert.Equal((288m, (decimal?)300m), (items.Single(i => i.Id == semOpcao.Id).Amount, items.Single(i => i.Id == semOpcao.Id).PlannedAmount));
        Assert.Equal((95m, (decimal?)80m), (items.Single(i => i.Id == maior.Id).Amount, items.Single(i => i.Id == maior.Id).PlannedAmount));
    }

    [Fact]
    public async Task Pagamento_parcial_de_lancamento_ja_pago_nao_divide_e_o_restante_de_serie_nao_entra_na_serie()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var pago = (await Create(t).ExecuteAsync(u, Cmd(desc: "Pago", amount: 500m, status: "paid"), default)).Single();
        await Settle(t).ExecuteAsync(u, pago.Id, 100m, leaveRemainderPending: true, paymentDate: null, ct: default);
        Assert.Single((await List(t).ExecuteAsync(u, 2026, 12, default)).Items, i => i.Description == "Pago");

        var serie = Contabilidade.Domain.Transactions.Transaction.Create(u, Contabilidade.Domain.Transactions.TransactionType.Expense, "Aluguel", 1000m,
            new DateOnly(2027, 1, 5), null, Contabilidade.Domain.Transactions.TransactionStatus.Pending, null, null, null, DateTime.UtcNow);
        serie.StartSeries(null);
        var resto = serie.PayPartially(400m, DateTime.UtcNow);
        Assert.True(serie.IsRecurring);                                  // a ocorrência continua na série
        Assert.False(resto.IsRecurring);                                 // o restante é avulso
        Assert.Equal((400m, 600m), (serie.Amount, resto.Amount));
    }

    [Fact]
    public void Pagamento_parcial_rejeita_valores_invalidos_objetivo_e_cartao()
    {
        var now = DateTime.UtcNow;
        Contabilidade.Domain.Transactions.Transaction Pending(decimal amount) => Contabilidade.Domain.Transactions.Transaction.Create(
            Guid.NewGuid(), Contabilidade.Domain.Transactions.TransactionType.Expense, "X", amount, new DateOnly(2027, 1, 5), null,
            Contabilidade.Domain.Transactions.TransactionStatus.Pending, null, null, null, now);

        Assert.Throws<DomainException>(() => Pending(100m).PayPartially(0m, now));
        Assert.Throws<DomainException>(() => Pending(100m).PayPartially(100m, now));
        Assert.Throws<DomainException>(() => Pending(100m).PayPartially(150m, now));
        var objetivo = Contabilidade.Domain.Transactions.Transaction.ForGoal(Guid.NewGuid(), Guid.NewGuid(), "Viagem", 1000m, new DateOnly(2027, 1, 5), null, now);
        Assert.Throws<DomainException>(() => objetivo.PayPartially(300m, now));
        var pago = Pending(100m); pago.MarkPaid();
        Assert.Throws<DomainException>(() => pago.PayPartially(50m, now));
    }

    [Fact]
    public async Task Baixa_registra_o_dia_do_pagamento_e_a_data_efetiva_passa_a_ser_ele()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var conta = (await Create(t).ExecuteAsync(u, Cmd(desc: "Internet", amount: 120m, date: "2026-12-28", status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, conta.Id, 120m, leaveRemainderPending: false, paymentDate: new DateOnly(2026, 12, 5), ct: default);

        var item = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == conta.Id);
        Assert.Equal((new DateOnly(2026, 12, 28), (DateOnly?)new DateOnly(2026, 12, 5)), (item.Date, item.SettledOn));   // programada x paga
    }

    [Fact]
    public async Task Baixa_sem_data_vale_hoje_e_pagar_antecipado_leva_o_lancamento_para_o_mes_do_pagamento()
    {
        using var t = new TestDb();   // hoje = 2026-12-15
        var u = (await t.AddRegisteredUserAsync()).Id;
        var jan = (await Create(t).ExecuteAsync(u, Cmd(desc: "Seguro", amount: 200m, date: "2027-01-10", status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, jan.Id, null, default);   // sem data: hoje

        var dez = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items;
        Assert.Equal(new DateOnly(2026, 12, 15), dez.Single(i => i.Id == jan.Id).SettledOn);
        Assert.DoesNotContain((await List(t).ExecuteAsync(u, 2027, 1, default)).Items, i => i.Id == jan.Id);
    }

    [Fact]
    public async Task Pagamento_parcial_data_so_a_parte_paga_e_o_restante_mantem_a_data_programada()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var gasolina = (await Create(t).ExecuteAsync(u, Cmd(desc: "Gasolina", amount: 800m, date: "2026-12-20", status: "pending"), default)).Single();

        await Settle(t).ExecuteAsync(u, gasolina.Id, 300m, leaveRemainderPending: true, paymentDate: new DateOnly(2026, 12, 5), ct: default);

        var items = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Where(i => i.Description == "Gasolina").ToList();
        var paga = items.Single(i => i.Status == "Paid");
        var resto = items.Single(i => i.Status == "Pending");
        Assert.Equal((new DateOnly(2026, 12, 5), 300m), (paga.SettledOn ?? paga.Date, paga.Amount));
        Assert.Equal((new DateOnly(2026, 12, 20), (DateOnly?)null, 500m), (resto.Date, resto.SettledOn, resto.Amount));
    }

    [Fact]
    public async Task Baixa_rejeita_data_futura_e_a_serie_nao_recria_a_ocorrencia_paga_em_outro_mes()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var tx = (await Create(t).ExecuteAsync(u, Cmd(desc: "Luz", amount: 100m, status: "pending"), default)).Single();
        await Assert.ThrowsAsync<DomainException>(() =>
            Settle(t).ExecuteAsync(u, tx.Id, 100m, leaveRemainderPending: false, paymentDate: new DateOnly(2026, 12, 20), ct: default));

        // Ocorrência de série programada para janeiro, paga em dezembro: janeiro não ganha uma segunda ocorrência.
        var cmd = new CreateTransactionCommand("expense", "Aluguel", 1000m, new DateOnly(2027, 1, 5), "pending", null, null, null, null, null, Recurrence: "monthly");
        var serie = (await Create(t).ExecuteAsync(u, cmd, default)).First();
        await Settle(t).ExecuteAsync(u, serie.Id, null, default);

        var jan = (await List(t).ExecuteAsync(u, 2027, 1, default)).Items.Where(i => i.Description == "Aluguel").ToList();
        Assert.Empty(jan);                                                         // o pago foi para dezembro...
        Assert.Single((await List(t).ExecuteAsync(u, 2026, 12, default)).Items, i => i.Description == "Aluguel");
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 2, default)).Items, i => i.Description == "Aluguel");   // ...e a série segue
    }

    [Fact]
    public async Task Editar_o_dia_do_pagamento_de_um_lancamento_pago()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var update = new UpdateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
        var conta = (await Create(t).ExecuteAsync(u, Cmd(desc: "Internet", amount: 120m, date: "2026-12-10", status: "pending"), default)).Single();
        await Settle(t).ExecuteAsync(u, conta.Id, 120m, leaveRemainderPending: false, paymentDate: new DateOnly(2026, 12, 5), ct: default);

        UpdateTransactionCommand Edit(string desc, DateOnly? settled) =>
            new("expense", desc, 120m, new DateOnly(2026, 12, 10), "paid", null, null, null, settled);

        await update.ExecuteAsync(u, conta.Id, Edit("Internet", new DateOnly(2026, 12, 8)), default);
        Assert.Equal(new DateOnly(2026, 12, 8), (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == conta.Id).SettledOn);

        await update.ExecuteAsync(u, conta.Id, Edit("Internet fibra", null), default);   // sem o campo: o dia continua
        var depois = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == conta.Id);
        Assert.Equal(("Internet fibra", (DateOnly?)new DateOnly(2026, 12, 8)), (depois.Description, depois.SettledOn));

        await Assert.ThrowsAsync<DomainException>(() => update.ExecuteAsync(u, conta.Id, Edit("Internet", new DateOnly(2026, 12, 30)), default));   // futuro
    }

    [Fact]
    public async Task Reabrir_como_pendente_apaga_o_dia_do_pagamento_e_pendente_para_pago_aceita_o_dia()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var update = new UpdateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
        var tx = (await Create(t).ExecuteAsync(u, Cmd(desc: "Mercado", amount: 50m, date: "2026-12-12", status: "pending"), default)).Single();
        await Settle(t).ExecuteAsync(u, tx.Id, null, default);

        await update.ExecuteAsync(u, tx.Id, new("expense", "Mercado", 50m, new DateOnly(2026, 12, 12), "pending", null, null, null, new DateOnly(2026, 12, 3)), default);
        var reaberto = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == tx.Id);
        Assert.Equal(("Pending", (DateOnly?)null), (reaberto.Status, reaberto.SettledOn));

        await update.ExecuteAsync(u, tx.Id, new("expense", "Mercado", 50m, new DateOnly(2026, 12, 12), "paid", null, null, null, new DateOnly(2026, 12, 3)), default);
        Assert.Equal(new DateOnly(2026, 12, 3), (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single(i => i.Id == tx.Id).SettledOn);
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
