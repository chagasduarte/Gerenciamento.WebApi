using Contabilidade.Application.Categories;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class ExpenseAdviceTests
{
    private static readonly Guid Food = SystemCatalog.CategoryId(1);   // Alimentação (essencial)
    private static readonly Guid Leisure = SystemCatalog.CategoryId(6); // Lazer (supérfluo)

    private static EvaluateExpense Advice(TestDb t) => new(t.Transactions, t.Categories, t.Budgets, t.Users, t.Accounts);

    private static async Task<Guid> Add(TestDb t, Guid user, string type, string desc, decimal amount, Guid? cat = null, string date = "2026-12-10")
    {
        var created = await new CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(user, new(type, desc, amount, DateOnly.Parse(date), "paid", cat, null, null, null, null), default);
        return created.Single().Id;
    }

    [Fact]
    public async Task Mercado_abaixo_de_20_por_cento_da_renda_esta_certo()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 5000m);
        var id = await Add(t, u, "expense", "Compras do mês", 950m, Food);

        var a = await Advice(t).ExecuteAsync(u, id, default);

        Assert.Equal("ok", a.Verdict);
        Assert.Contains("Você fez certo", a.Message);
        Assert.Contains("19%", a.Message);
    }

    [Fact]
    public async Task Mercado_acima_da_referencia_pede_atencao()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 4000m);
        var id = await Add(t, u, "expense", "Compras do mês", 1200m, Food); // 30%

        var a = await Advice(t).ExecuteAsync(u, id, default);

        Assert.Equal("attention", a.Verdict);
        Assert.Contains("acima da referência", a.Message);
    }

    [Fact]
    public async Task Gasto_superfluo_com_orcamento_baixo_e_desaconselhado()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 3000m);
        await Add(t, u, "expense", "Aluguel", 2900m); // quase toda a renda
        var id = await Add(t, u, "expense", "Blusa nova", 250m, Leisure);

        var a = await Advice(t).ExecuteAsync(u, id, default);

        Assert.Equal("avoid", a.Verdict);
        Assert.Contains("não é prioritário", a.Message);
        Assert.Contains("negativo", a.Message);
    }

    [Fact]
    public async Task Gasto_superfluo_que_cabe_com_folga_e_ok()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 8000m);
        var id = await Add(t, u, "expense", "Cinema", 60m, Leisure);

        Assert.Equal("ok", (await Advice(t).ExecuteAsync(u, id, default)).Verdict);
    }

    [Fact]
    public async Task Orcamento_da_categoria_estourado_e_considerado()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 8000m);
        await new Contabilidade.Application.Budgets.CreateBudget(t.Budgets, t.Categories, t.Users, t.Clock)
            .ExecuteAsync(u, new(Leisure, null, 100m, 2026, 12), default);
        await Add(t, u, "expense", "Show", 90m, Leisure);
        var id = await Add(t, u, "expense", "Parque", 60m, Leisure);

        var a = await Advice(t).ExecuteAsync(u, id, default);

        Assert.Equal("avoid", a.Verdict);
        Assert.Contains(a.Facts, f => f.Label == "Orçamento da categoria");
    }

    [Fact]
    public async Task Sem_renda_nao_avalia_e_so_vale_para_despesas_do_proprio_usuario()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var other = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;
        var exp = await Add(t, u, "expense", "Algo", 10m, Food);

        Assert.Equal("unknown", (await Advice(t).ExecuteAsync(u, exp, default)).Verdict);
        var inc = await Add(t, u, "income", "Salário", 100m);
        await Assert.ThrowsAsync<DomainException>(() => Advice(t).ExecuteAsync(u, inc, default));
        await Assert.ThrowsAsync<NotFoundException>(() => Advice(t).ExecuteAsync(other, exp, default));
    }

    [Fact]
    public async Task Prioridade_da_categoria_e_salva_e_validada()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var create = new CreateCategory(t.Categories, t.Users, t.Clock);

        var c = await create.ExecuteAsync(u, new("Roupas", "Expense", null, null, "superfluous"), default);
        Assert.Equal("Superfluous", c.Priority);
        Assert.Null((await create.ExecuteAsync(u, new("Pets", "Expense", null, null), default)).Priority);
        await Assert.ThrowsAsync<DomainException>(() => create.ExecuteAsync(u, new("X", "Expense", null, null, "talvez"), default));

        var updated = await new UpdateCategory(t.Categories, t.Users).ExecuteAsync(u, c.Id, new("Roupas", "Expense", null, null, "important"), default);
        Assert.Equal("Important", updated.Priority);

        var system = (await new ListCategories(t.Categories, t.Users).ExecuteAsync(u, default)).Single(x => x.Name == "Moradia");
        Assert.Equal("Essential", system.Priority);
    }

    [Fact]
    public async Task Reserva_em_contas_aparece_no_parecer()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await new Contabilidade.Application.Wealth.CreateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(u, new("Poupança", "savings", 500m), default);
        await Add(t, u, "income", "Salário", 5000m);
        var id = await Add(t, u, "expense", "Compras do mês", 900m, Food);

        var a = await Advice(t).ExecuteAsync(u, id, default);

        Assert.Contains(a.Facts, f => f.Label == "Guardado em contas");
    }
}
