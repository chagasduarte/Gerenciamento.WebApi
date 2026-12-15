using Contabilidade.Application.Loans;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class LoanTests
{
    private static CreateLoan Create(TestDb t) => new(t.Loans, t.Users, t.Clock);
    private static PayLoanInstallment Pay(TestDb t) => new(t.Loans, t.Transactions, t.Users, t.Clock);

    private static CreateLoanCommand Contract(int n = 3, decimal rate = 2m, decimal installment = 400m, decimal principal = 1000m) =>
        new("Banco X", principal, rate, n, installment, new DateOnly(2027, 1, 31));

    [Fact]
    public async Task Cronograma_separa_juros_de_amortizacao_e_a_ultima_parcela_zera_o_saldo()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(), default);

        Assert.Equal(3, loan.Installments.Count);
        var first = loan.Installments[0];
        Assert.Equal(20m, first.Interest);       // 1000 × 2%
        Assert.Equal(380m, first.Principal);
        Assert.Equal(12.4m, loan.Installments[1].Interest); // (1000 − 380) × 2%
        Assert.Equal(1000m, loan.Installments.Sum(i => i.Principal));
        Assert.All(loan.Installments, i => Assert.Equal(400m, i.Amount));
        Assert.Equal("Active", loan.Loan.Status);
        Assert.Equal(new DateOnly(2026, 12, 15), loan.Loan.ContractedAt);
    }

    [Fact]
    public async Task Sem_juros_amortiza_o_valor_cheio_e_a_ultima_leva_o_resto()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(3, 0m, 400m), default);

        Assert.All(loan.Installments, i => Assert.Equal(0m, i.Interest));
        Assert.Equal([400m, 400m, 200m], loan.Installments.Select(i => i.Principal));
    }

    [Fact]
    public void Vencimento_mantem_o_dia_e_limita_ao_ultimo_dia_do_mes()
    {
        var first = new DateOnly(2027, 1, 31);
        Assert.Equal(new DateOnly(2027, 2, 28), Loan.DueDate(first, 1));
        Assert.Equal(new DateOnly(2027, 3, 31), Loan.DueDate(first, 2));
        Assert.Equal(new DateOnly(2028, 1, 31), Loan.DueDate(first, 12));
        Assert.Equal(new DateOnly(2028, 2, 29), Loan.DueDate(first, 13));
    }

    [Theory]
    [InlineData("", 1000, 2, 3, 400)]
    [InlineData("Banco", 0, 2, 3, 400)]
    [InlineData("Banco", 1000, -1, 3, 400)]
    [InlineData("Banco", 1000, 2, 0, 400)]
    [InlineData("Banco", 1000, 2, 361, 400)]
    [InlineData("Banco", 1000, 2, 3, 0)]
    public async Task Contrato_invalido_e_recusado(string inst, decimal principal, decimal rate, int n, decimal amount)
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id,
            new(inst, principal, rate, n, amount, new DateOnly(2027, 1, 10)), default));
    }

    [Fact]
    public async Task Pagar_parcela_gera_saida_paga_e_atualiza_as_metricas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(), default);

        var after = await Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, loan.Installments[0].Id, new(50m, 0m, "PIX", null), default);

        Assert.Equal(350m, after.TotalPaid);
        Assert.Equal(50m, after.TotalDiscounts);
        Assert.Equal(800m, after.RemainingBalance);
        Assert.Equal("Paid", after.Installments[0].Status);

        var month = await t.Transactions.ListMonthAsync(u.Id, 2026, 12, default);
        var expense = Assert.Single(month);
        Assert.Equal(TransactionType.Expense, expense.Type);
        Assert.Equal(TransactionStatus.Paid, expense.Status);
        Assert.Equal(350m, expense.Amount);
        Assert.Equal("Parcela Empréstimo #1 - Banco X", expense.Description);
    }

    [Fact]
    public async Task Parcela_ja_paga_nao_paga_de_novo_e_nao_duplica_a_saida()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(), default);
        var id = loan.Installments[0].Id;
        await Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, id, new(0, 0, "PIX", null), default);

        var ex = await Assert.ThrowsAsync<DomainException>(() => Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, id, new(0, 0, "PIX", null), default));
        Assert.Equal("Esta parcela já foi quitada.", ex.Message);
        Assert.Single(await t.Transactions.ListMonthAsync(u.Id, 2026, 12, default));
    }

    [Fact]
    public async Task Desconto_maior_que_a_parcela_ou_metodo_vazio_sao_recusados_sem_gravar_nada()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(), default);
        var id = loan.Installments[0].Id;

        await Assert.ThrowsAsync<DomainException>(() => Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, id, new(401m, 0, "PIX", null), default));
        await Assert.ThrowsAsync<DomainException>(() => Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, id, new(0, 0, " ", null), default));
        await Assert.ThrowsAsync<DomainException>(() => Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, id, new(400m, 0, "PIX", null), default)); // pago = 0

        Assert.Empty(await t.Transactions.ListMonthAsync(u.Id, 2026, 12, default));
        Assert.Equal(1200m, (await new GetLoan(t.Loans, t.Users).ExecuteAsync(u.Id, loan.Loan.Id, default)).RemainingBalance);
    }

    [Fact]
    public async Task Multa_soma_ao_valor_pago_e_a_ultima_parcela_quita_o_contrato()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var loan = await Create(t).ExecuteAsync(u.Id, Contract(2, 0m, 500m), default);

        await Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, loan.Installments[0].Id, new(0, 10m, "Boleto", null), default);
        var done = await Pay(t).ExecuteAsync(u.Id, loan.Loan.Id, loan.Installments[1].Id, new(0, 0, "Boleto", null), default);

        Assert.Equal(1010m, done.TotalPaid);
        Assert.Equal(0m, done.RemainingBalance);
        Assert.Equal("PaidOff", done.Loan.Status);
    }

    [Fact]
    public async Task Empréstimo_de_outro_usuario_responde_nao_encontrado_e_a_lista_e_isolada()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync();
        var b = await t.AddRegisteredUserAsync("outra@example.com", "111.444.777-35");
        var loan = await Create(t).ExecuteAsync(a.Id, Contract(), default);

        await Assert.ThrowsAsync<NotFoundException>(() => new GetLoan(t.Loans, t.Users).ExecuteAsync(b.Id, loan.Loan.Id, default));
        await Assert.ThrowsAsync<NotFoundException>(() => Pay(t).ExecuteAsync(b.Id, loan.Loan.Id, loan.Installments[0].Id, new(0, 0, "PIX", null), default));
        Assert.Empty(await new ListLoans(t.Loans, t.Users).ExecuteAsync(b.Id, default));
        Assert.Single(await new ListLoans(t.Loans, t.Users).ExecuteAsync(a.Id, default));
    }
}
