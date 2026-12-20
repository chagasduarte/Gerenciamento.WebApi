using System.Text.Json;
using Contabilidade.Application.Budgets;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Legacy;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Tests;

public class BudgetTests
{
    private static CreateBudget Create(TestDb t) => new(t.Budgets, t.Categories, t.Users, t.Clock);
    private static GetBudgetSummary Summary(TestDb t) => new(t.Budgets, t.Transactions, t.Categories, t.Users);
    private static CreateTransaction Tx(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);

    private static async Task<(Category Food, Subcategory Market, Category Salary)> CatsAsync(TestDb t, Guid userId)
    {
        var cats = await t.Categories.ListVisibleAsync(userId, default);
        var food = cats.Single(c => c.Name == "Alimentação");
        var market = (await t.Categories.ListSubcategoriesVisibleAsync(userId, default)).First(s => s.CategoryId == food.Id);
        var salary = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(userId, new SaveCategoryCommand("Salário extra", "income", null, null), default);
        return (food, market, (await t.Categories.ListVisibleAsync(userId, default)).Single(c => c.Id == salary.Id));
    }

    private static CreateTransactionCommand Spend(Guid cat, decimal amount, string status) =>
        new("expense", "Gasto", amount, new DateOnly(2026, 12, 10), status, cat, null, null, null, null);

    [Fact]
    public async Task Resumo_compara_planejado_com_realizado_pago_e_pendente_do_mes()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, _) = await CatsAsync(t, u.Id);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 12), default);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m, 2026, 12), default);
        await Tx(t).ExecuteAsync(u.Id, Spend(food.Id, 120m, "paid"), default);
        await Tx(t).ExecuteAsync(u.Id, Spend(food.Id, 80m, "pending"), default);
        await Tx(t).ExecuteAsync(u.Id, new("expense", "Outro mês", 999m, new DateOnly(2027, 1, 10), "paid", food.Id, null, null, null, null), default);

        var r = await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default);

        var line = r.Categories.Single();
        Assert.Equal("Alimentação", line.Name);
        Assert.Equal((800m, 120m, 80m), (line.Planned, line.Paid, line.Pending));
        Assert.Equal(["Categoria inteira", market.Name], line.Lines.Select(l => l.Subcategory ?? "Categoria inteira"));
        Assert.Equal((800m, 120m, 80m), (r.Totals.Planned, r.Totals.Paid, r.Totals.Pending));
    }

    [Fact]
    public async Task Categoria_com_gasto_e_sem_orcamento_aparece_com_planejado_zero_e_receitas_ficam_separadas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, _, salary) = await CatsAsync(t, u.Id);
        await Tx(t).ExecuteAsync(u.Id, Spend(food.Id, 50m, "paid"), default);
        await Create(t).ExecuteAsync(u.Id, new(salary.Id, null, 3000m, 2026, 12), default);
        await Tx(t).ExecuteAsync(u.Id, new("income", "Bônus", 1000m, new DateOnly(2026, 12, 5), "paid", salary.Id, null, null, null, null), default);

        var expense = await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default);
        var income = await Summary(t).ExecuteAsync(u.Id, 2026, 12, "income", default);

        Assert.Equal((0m, 50m), (expense.Categories.Single().Planned, expense.Categories.Single().Paid));
        Assert.Empty(expense.Categories.Single().Lines);
        Assert.Equal((3000m, 1000m), (income.Totals.Planned, income.Totals.Paid));
    }

    [Fact]
    public async Task Orcamento_repetido_no_mes_e_recusado_e_valores_invalidos_tambem()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, _) = await CatsAsync(t, u.Id);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 100m, 2026, 12), default);

        await Assert.ThrowsAsync<AlreadyExistsException>(() => Create(t).ExecuteAsync(u.Id, new(food.Id, null, 50m, 2026, 12), default));
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 50m, 2027, 1), default);        // outro mês pode
        await Create(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 50m, 2026, 12), default);   // outra linha pode
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, new(food.Id, null, 0m, 2026, 11), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, new(Guid.NewGuid(), null, 10m, 2026, 11), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, new(food.Id, null, 10m, 2026, 13), default));
        var other = (await t.Categories.ListVisibleAsync(u.Id, default)).First(c => c.Id != food.Id);
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, new(other.Id, market.Id, 10m, 2026, 11), default));
    }

    [Fact]
    public async Task Edita_e_exclui_so_do_proprio_usuario_e_apagar_a_categoria_leva_o_orcamento()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@example.com", "529.982.247-25");
        var b = await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35");
        var mine = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(a.Id, new SaveCategoryCommand("Pets", "expense", null, null), default);
        var line = await Create(t).ExecuteAsync(a.Id, new(mine.Id, null, 100m, 2026, 12), default);

        await new UpdateBudget(t.Budgets, t.Users).ExecuteAsync(a.Id, line.Id, 250m, default);
        Assert.Equal(250m, (await Summary(t).ExecuteAsync(a.Id, 2026, 12, "expense", default)).Totals.Planned);
        await Assert.ThrowsAsync<NotFoundException>(() => new UpdateBudget(t.Budgets, t.Users).ExecuteAsync(b.Id, line.Id, 1m, default));
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteBudget(t.Budgets, t.Users).ExecuteAsync(b.Id, line.Id, default));

        await new DeleteCategory(t.Categories, t.Users).ExecuteAsync(a.Id, mine.Id, default);
        Assert.Equal(0, await t.Db.Budgets.CountAsync());
    }

    [Fact]
    public async Task Importa_orcamentos_do_sistema_antigo_sem_duplicar()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");
        const string json = """
        { "user": { "id": 1, "email": "chagas@example.com", "nome": "Chagas" }, "cards": [], "transactions": [],
          "categories": [ { "id": 1, "nome": "Alimentação", "icone": "x", "cor": "#fff", "tipo": "despesa", "userid": null } ],
          "subcategories": [ { "id": 1, "idcategoria": 1, "nome": "Supermercado", "icone": "x", "cor": "#fff", "userid": null } ],
          "budgets": [ { "id": 7, "categoriaid": 1, "subcategoriaid": null, "valor": 800.00, "tipo": "despesa", "data": "2026-12-01" },
                       { "id": 8, "categoriaid": 1, "subcategoriaid": 1, "valor": 300.00, "tipo": "despesa", "data": "2026-12-01" } ] }
        """;
        var importer = new ImportLegacyData(t.Users, t.Cards, t.Transactions, t.Categories, t.Budgets, t.Goals, t.Loans, t.Clock);

        var first = await importer.ExecuteAsync(JsonSerializer.Deserialize<LegacyExport>(json)!, null, default);
        var second = await importer.ExecuteAsync(JsonSerializer.Deserialize<LegacyExport>(json)!, null, default);

        Assert.Equal(2, first.BudgetsImported);
        Assert.Equal(0, second.BudgetsImported);
        Assert.Equal(2, await t.Db.Budgets.CountAsync());
    }

    [Fact]
    public async Task Copiar_mes_anterior_cria_as_linhas_no_mes_de_destino_incluindo_receitas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, salary) = await CatsAsync(t, u.Id);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 11), default);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m, 2026, 11), default);
        await Create(t).ExecuteAsync(u.Id, new(salary.Id, null, 4000m, 2026, 11), default);

        var r = await new CopyPreviousMonthBudgets(t.Budgets, t.Users, t.Clock).ExecuteAsync(u.Id, 2026, 12, default);

        Assert.Equal(new CopyBudgetsResult(3, 0), r);
        var despesas = await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default);
        var receitas = await Summary(t).ExecuteAsync(u.Id, 2026, 12, "income", default);
        Assert.Equal(800m, despesas.Totals.Planned);
        Assert.Equal(4000m, receitas.Totals.Planned);
        // O mês de origem não muda.
        Assert.Equal(800m, (await Summary(t).ExecuteAsync(u.Id, 2026, 11, "expense", default)).Totals.Planned);
    }

    [Fact]
    public async Task Copiar_mes_anterior_nao_sobrescreve_linhas_que_ja_existem_no_destino()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, _) = await CatsAsync(t, u.Id);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 11), default);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m, 2026, 11), default);
        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 650m, 2026, 12), default);

        var copy = new CopyPreviousMonthBudgets(t.Budgets, t.Users, t.Clock);
        var r = await copy.ExecuteAsync(u.Id, 2026, 12, default);

        Assert.Equal(new CopyBudgetsResult(1, 1), r);
        Assert.Equal(950m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default)).Totals.Planned);

        // Repetir não duplica nada.
        Assert.Equal(new CopyBudgetsResult(0, 2), await copy.ExecuteAsync(u.Id, 2026, 12, default));
    }

    [Fact]
    public async Task Copiar_mes_anterior_sem_planejamento_nao_faz_nada_e_vira_o_ano()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, _, _) = await CatsAsync(t, u.Id);
        var copy = new CopyPreviousMonthBudgets(t.Budgets, t.Users, t.Clock);
        Assert.Equal(new CopyBudgetsResult(0, 0), await copy.ExecuteAsync(u.Id, 2026, 12, default));

        await Create(t).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 12), default);
        Assert.Equal(new CopyBudgetsResult(1, 0), await copy.ExecuteAsync(u.Id, 2027, 1, default));
    }
}
