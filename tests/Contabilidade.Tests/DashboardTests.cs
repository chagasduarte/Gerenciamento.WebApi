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
    public async Task Projecao_retorna_12_meses_e_acumulado_soma_so_o_proprio_ano()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Save(t,
            Tx(u.Id, TransactionType.Income, 1000, "2026-11-05"),   // ano anterior: nao entra no acumulado
            Tx(u.Id, TransactionType.Expense, 300, "2026-12-10"),
            Tx(u.Id, TransactionType.Income, 500, "2027-02-01"),
            Tx(u.Id, TransactionType.Expense, 200, "2027-02-15", TransactionStatus.Pending));

        var months = await new GetYearProjection(t.Transactions, t.Users).ExecuteAsync(u.Id, 2027, default);

        Assert.Equal(12, months.Count);
        Assert.Equal(0, months[0].Accumulated);                   // janeiro sem lançamentos
        Assert.Equal(500, months[1].Income);
        Assert.Equal(200, months[1].Expense);
        Assert.Equal(300, months[1].Balance);
        Assert.Equal(300, months[1].Accumulated);
        Assert.Equal(300, months[11].Accumulated);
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
    public async Task Resumo_do_mes_soma_pendencias_e_projeta_o_saldo()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Save(t,
            Tx(u.Id, TransactionType.Income, 5000, "2027-02-01"),                              // pago
            Tx(u.Id, TransactionType.Income, 1000, "2027-02-20", TransactionStatus.Pending),
            Tx(u.Id, TransactionType.Expense, 300, "2027-02-05"),                              // pago
            Tx(u.Id, TransactionType.Expense, 200, "2027-02-25", TransactionStatus.Pending),
            Tx(u.Id, TransactionType.Expense, 999, "2027-03-05"));                             // outro mês

        var s = await new GetMonthSummary(t.Transactions, t.Users, t.Categories, new Contabilidade.Application.Transactions.RecurrenceWindow(t.Transactions, t.Clock), t.Accounts)
            .ExecuteAsync(u.Id, 2027, 2, new DateOnly(2027, 2, 10), default);

        Assert.Equal(6000, s.MonthIncome);
        Assert.Equal(1000, s.PendingIncome);
        Assert.Equal(500, s.MonthExpenses);
        Assert.Equal(200, s.PendingExpenses);
        Assert.Equal(4700, s.CurrentBalance);                  // pagos até o fim de fev: 5000 - 300
        Assert.Equal(5500, s.ProjectedBalance);                // 4700 + 1000 - 200
        Assert.Equal(["Pending", "Paid"], s.Expenses.Select(e => e.Status));   // data decrescente
    }

    [Fact]
    public async Task Resumo_traz_a_soma_dos_saldos_das_contas_inclusive_negativos()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var outro = await t.AddRegisteredUserAsync("outro@x.com", "111.444.777-35");
        var now = DateTime.UtcNow;
        await t.Accounts.AddAsync(Contabilidade.Domain.Accounts.Account.Create(u.Id, "Corrente", Contabilidade.Domain.Accounts.AccountType.Checking, 1500.50m, now), default);
        await t.Accounts.AddAsync(Contabilidade.Domain.Accounts.Account.Create(u.Id, "Poupança", Contabilidade.Domain.Accounts.AccountType.Savings, 3000m, now), default);
        await t.Accounts.AddAsync(Contabilidade.Domain.Accounts.Account.Create(u.Id, "Cheque especial", Contabilidade.Domain.Accounts.AccountType.Other, -200m, now), default);
        await t.Accounts.AddAsync(Contabilidade.Domain.Accounts.Account.Create(outro.Id, "De outro usuário", Contabilidade.Domain.Accounts.AccountType.Wallet, 99999m, now), default);
        await t.Accounts.SaveChangesAsync(default);

        var s = await new GetMonthSummary(t.Transactions, t.Users, t.Categories,
                new Contabilidade.Application.Transactions.RecurrenceWindow(t.Transactions, t.Clock), t.Accounts)
            .ExecuteAsync(u.Id, 2027, 2, new DateOnly(2027, 2, 10), default);

        Assert.Equal(4300.50m, s.AccountsBalance);        // 1500,50 + 3000 − 200; saldo de outro usuário fica de fora
    }

    [Fact]
    public async Task Sobra_de_meses_anteriores_soma_as_sobras_de_todos_os_meses_antes_do_escolhido_de_qualquer_ano()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = Contabilidade.Domain.Cards.Card.Create(u.Id, "Inter", 1000, 1, 7, DateTime.UtcNow);
        await t.Cards.AddAsync(card, default);
        await Save(t,
            Tx(u.Id, TransactionType.Income, 100, "2026-12-10"),                                   // ano anterior também conta
            Tx(u.Id, TransactionType.Income, 1000, "2027-01-05"),
            Tx(u.Id, TransactionType.Expense, 400, "2027-01-20"),                                  // sobra de jan: +600
            Tx(u.Id, TransactionType.Income, 500, "2027-02-05"),
            Tx(u.Id, TransactionType.Expense, 500, "2027-02-10", TransactionStatus.Pending),       // pendente conta: fev = 0
            Tx(u.Id, TransactionType.Expense, 80, "2027-02-20", cardId: card.Id, payment: "2027-03-07"), // cartão: entra em março
            Tx(u.Id, TransactionType.Income, 2000, "2027-03-05"),                                  // mês escolhido: não entra
            Tx(u.Id, TransactionType.Expense, 50, "2027-04-05"));                                  // mês seguinte: não entra
        var useCase = new GetMonthSummary(t.Transactions, t.Users, t.Categories, new Contabilidade.Application.Transactions.RecurrenceWindow(t.Transactions, t.Clock), t.Accounts);

        var jan = await useCase.ExecuteAsync(u.Id, 2027, 1, new DateOnly(2027, 2, 10), default);
        var mar = await useCase.ExecuteAsync(u.Id, 2027, 3, new DateOnly(2027, 2, 10), default);

        Assert.Equal(100, jan.PreviousSurplus);   // só dez/2026
        Assert.Equal(700, mar.PreviousSurplus);   // 100 (dez) + 600 (jan) + 0 (fev)
        Assert.Equal(2000, mar.MonthIncome);
        Assert.Equal(80, mar.MonthExpenses);      // despesa do cartão pela fatura de março
    }

    [Fact]
    public async Task Resumo_marca_origem_cartao_e_rejeita_mes_invalido()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var card = Contabilidade.Domain.Cards.Card.Create(u.Id, "Inter", 1000, 1, 7, DateTime.UtcNow);
        await t.Cards.AddAsync(card, default);
        await Save(t, Tx(u.Id, TransactionType.Expense, 80, "2027-01-20", cardId: card.Id, payment: "2027-02-07"));

        var useCase = new GetMonthSummary(t.Transactions, t.Users, t.Categories, new Contabilidade.Application.Transactions.RecurrenceWindow(t.Transactions, t.Clock), t.Accounts);
        var s = await useCase.ExecuteAsync(u.Id, 2027, 2, new DateOnly(2027, 2, 10), default);

        Assert.Equal("Card", Assert.Single(s.Expenses).Origin);
        await Assert.ThrowsAsync<Contabilidade.Domain.Common.DomainException>(
            () => useCase.ExecuteAsync(u.Id, 2027, 13, new DateOnly(2027, 2, 10), default));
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
