using Contabilidade.Application.Loans;
using Contabilidade.Application.Wealth;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class WealthTests
{
    private static CreateAccount NewAccount(TestDb t) => new(t.Accounts, t.Users, t.Clock);
    private static CreateInvestment NewInvestment(TestDb t) => new(t.Investments, t.Users, t.Clock);
    private static GetNetWorth NetWorth(TestDb t) => new(t.Accounts, t.Investments, t.Loans, t.Users);

    [Fact]
    public async Task Conta_e_criada_editada_e_excluida()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var a = await NewAccount(t).ExecuteAsync(u, new("Nubank", "checking", 1500.456m), default);
        Assert.Equal(1500.46m, a.Balance);
        Assert.Equal("Checking", a.Type);

        var updated = await new UpdateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(u, a.Id, new("Nubank", "Savings", -200m), default);
        Assert.Equal(-200m, updated.Balance); // cheque especial
        Assert.Single(await new ListAccounts(t.Accounts, t.Users).ExecuteAsync(u, default));

        await new DeleteAccount(t.Accounts, t.Users).ExecuteAsync(u, a.Id, default);
        Assert.Empty(await new ListAccounts(t.Accounts, t.Users).ExecuteAsync(u, default));
    }

    [Fact]
    public async Task Valida_conta_e_investimento()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        await Assert.ThrowsAsync<DomainException>(() => NewAccount(t).ExecuteAsync(u, new("  ", "checking", 0), default));
        await Assert.ThrowsAsync<DomainException>(() => NewAccount(t).ExecuteAsync(u, new("X", "cofre", 0), default));
        await Assert.ThrowsAsync<DomainException>(() => NewInvestment(t).ExecuteAsync(u, new("CDB", "fixedincome", null, -1m, 10m), default));
        await Assert.ThrowsAsync<DomainException>(() => NewInvestment(t).ExecuteAsync(u, new("CDB", "bitcoin?", null, 1m, 10m), default));
    }

    [Fact]
    public async Task Investimento_calcula_lucro_e_rentabilidade()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var i = await NewInvestment(t).ExecuteAsync(u, new("Tesouro Selic", "FixedIncome", "Tesouro", 10_000m, 10_850m), default);
        Assert.Equal(850m, i.Profit);
        Assert.Equal(8.5m, i.ProfitPercent);

        var zero = await NewInvestment(t).ExecuteAsync(u, new("Ação", "Stocks", null, 0m, 0m), default);
        Assert.Equal(0m, zero.ProfitPercent);
    }

    [Fact]
    public async Task Patrimonio_soma_contas_e_investimentos_e_desconta_a_divida_de_emprestimos()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await NewAccount(t).ExecuteAsync(u, new("Corrente", "checking", 3000m), default);
        await NewAccount(t).ExecuteAsync(u, new("Poupança", "savings", 7000m), default);
        await NewInvestment(t).ExecuteAsync(u, new("CDB", "fixedincome", null, 5000m, 5400m), default);
        await new CreateLoan(t.Loans, t.Users, t.Clock).ExecuteAsync(u, new("Banco", 3000m, 1.5m, 3, 1100m, new DateOnly(2027, 1, 10)), default);

        var n = await NetWorth(t).ExecuteAsync(u, default);

        Assert.Equal(10_000m, n.Accounts);
        Assert.Equal(5400m, n.InvestmentsValue);
        Assert.Equal(400m, n.InvestmentsProfit);
        Assert.Equal(3300m, n.LoanDebt); // 3 parcelas de 1.100
        Assert.Equal(12_100m, n.Total);
    }

    [Fact]
    public async Task Dados_sao_isolados_por_usuario()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var b = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;
        var acc = await NewAccount(t).ExecuteAsync(a, new("Minha", "checking", 100m), default);
        var inv = await NewInvestment(t).ExecuteAsync(a, new("Meu", "other", null, 1m, 1m), default);

        Assert.Empty(await new ListAccounts(t.Accounts, t.Users).ExecuteAsync(b, default));
        await Assert.ThrowsAsync<NotFoundException>(() => new UpdateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(b, acc.Id, new("X", "checking", 0), default));
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteInvestment(t.Investments, t.Users).ExecuteAsync(b, inv.Id, default));
        Assert.Equal(0m, (await NetWorth(t).ExecuteAsync(b, default)).Total);
    }
}
