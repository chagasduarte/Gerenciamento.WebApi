using Contabilidade.Application.Dashboard;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class DashboardTests
{
    private static Transaction Tx(Guid user, TransactionType type, decimal amount, string date,
        TransactionStatus status = TransactionStatus.Paid, Guid? cardId = null, string? payment = null,
        Installment? installment = null, string description = "x") =>
        Transaction.Create(user, type, description, amount, DateOnly.Parse(date),
            payment is null ? null : DateOnly.Parse(payment), status, cardId, installment, null, DateTime.UtcNow);

    private static async Task Save(TestDb t, params Transaction[] txs)
    {
        await t.Transactions.AddRangeAsync(txs, default);
        await t.Transactions.SaveChangesAsync(default);
    }

    [Fact]
    public async Task Projecao_retorna_12_meses_e_acumulado_parte_do_saldo_dos_anos_anteriores()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Save(t,
            Tx(u.Id, TransactionType.Income, 1000, "2026-11-05"),   // ano anterior: saldo inicial 1000 - 300
            Tx(u.Id, TransactionType.Expense, 300, "2026-12-10"),
            Tx(u.Id, TransactionType.Income, 500, "2027-02-01"),
            Tx(u.Id, TransactionType.Expense, 200, "2027-02-15", TransactionStatus.Pending));

        var months = await new GetYearProjection(t.Transactions, t.Users).ExecuteAsync(u.Id, 2027, default);

        Assert.Equal(12, months.Count);
        Assert.Equal(700, months[0].Accumulated);                 // janeiro sem lançamentos mantém o saldo
        Assert.Equal(500, months[1].Income);
        Assert.Equal(200, months[1].Expense);
        Assert.Equal(300, months[1].Balance);
        Assert.Equal(1000, months[1].Accumulated);                // 700 + 300
        Assert.Equal(1000, months[11].Accumulated);
    }

    [Fact]
    public async Task Compra_no_cartao_conta_na_data_do_pagamento_da_fatura()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = Contabilidade.Domain.Cards.Card.Create(u.Id, "Inter", 1000, 1, 7, DateTime.UtcNow);
        await t.Cards.AddAsync(card, default);
        await Save(t, Tx(u.Id, TransactionType.Expense, 80, "2027-01-20", cardId: card.Id, payment: "2027-02-07"));

        var months = await new GetYearProjection(t.Transactions, t.Users).ExecuteAsync(u.Id, 2027, default);

        Assert.Equal(0, months[0].Expense);
        Assert.Equal(80, months[1].Expense);
    }

    [Fact]
    public async Task Dados_de_outro_usuario_nao_aparecem()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@x.com", "529.982.247-25");
        var b = await t.AddRegisteredUserAsync("b@x.com", "111.444.777-35");
        await Save(t, Tx(b.Id, TransactionType.Income, 999, "2027-03-01"));

        var months = await new GetYearProjection(t.Transactions, t.Users).ExecuteAsync(a.Id, 2027, default);

        Assert.All(months, m => Assert.Equal(0, m.Accumulated));
    }

    [Fact]
    public async Task Calendario_agrupa_parcelas_por_compra_e_so_lista_o_ano_pedido()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = Guid.NewGuid();
        await Save(t,
            Tx(u.Id, TransactionType.Expense, 329.57m, "2026-12-01", description: "MacBook - Parcela", installment: new(g, 4, 12)),
            Tx(u.Id, TransactionType.Expense, 329.57m, "2027-01-01", TransactionStatus.Pending, description: "MacBook - Parcela", installment: new(g, 5, 12)),
            Tx(u.Id, TransactionType.Expense, 329.57m, "2027-02-01", TransactionStatus.Pending, description: "MacBook - Parcela", installment: new(g, 6, 12)),
            Tx(u.Id, TransactionType.Expense, 50, "2027-02-01", description: "Mercado"));   // não é parcelado

        var plans = await new GetInstallmentTimeline(t.Transactions, t.Users).ExecuteAsync(u.Id, 2027, default);

        var plan = Assert.Single(plans);
        Assert.Equal("MacBook", plan.Description);
        Assert.Equal(12, plan.TotalInstallments);
        Assert.Equal([1, 2], plan.Payments.Select(p => p.Month));
        Assert.All(plan.Payments, p => Assert.False(p.Paid));
    }

    [Fact]
    public async Task Usuario_sem_cadastro_concluido_e_recusado()
    {
        using var t = new TestDb();
        var pending = Contabilidade.Domain.Users.User.RegisterFromExternalLogin(
            Contabilidade.Domain.Users.ExternalLogin.Create("github", "9"),
            Contabilidade.Domain.Users.Email.Create("p@x.com"), "P", null, DateTime.UtcNow);
        await t.Users.AddAsync(pending, default);
        await t.Users.SaveChangesAsync(default);

        await Assert.ThrowsAsync<Contabilidade.Domain.Common.DomainException>(() =>
            new GetYearProjection(t.Transactions, t.Users).ExecuteAsync(pending.Id, 2027, default));
    }
}
