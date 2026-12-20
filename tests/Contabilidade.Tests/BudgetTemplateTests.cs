using Contabilidade.Application.Budgets;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class BudgetTemplateTests
{
    private static CreateTemplateItem Add(TestDb t) => new(t.BudgetTemplate, t.Categories, t.Users, t.Clock);
    private static GetBudgetTemplate Get(TestDb t) => new(t.BudgetTemplate, t.Categories, t.Users);
    private static ApplyBudgetTemplate Apply(TestDb t) => new(t.BudgetTemplate, t.Budgets, t.Users, t.Clock);
    private static CreateBudget CreateMonth(TestDb t) => new(t.Budgets, t.Categories, t.Users, t.Clock);
    private static GetBudgetSummary Summary(TestDb t) => new(t.Budgets, t.Transactions, t.Categories, t.Users);

    private static async Task<(Category Food, Subcategory Market, Category Salary)> CatsAsync(TestDb t, Guid userId)
    {
        var cats = await t.Categories.ListVisibleAsync(userId, default);
        var food = cats.Single(c => c.Name == "Alimentação");
        var market = (await t.Categories.ListSubcategoriesVisibleAsync(userId, default)).First(s => s.CategoryId == food.Id);
        var salary = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(userId, new SaveCategoryCommand("Salário extra", "income", null, null), default);
        return (food, market, (await t.Categories.ListVisibleAsync(userId, default)).Single(c => c.Id == salary.Id));
    }

    [Fact]
    public async Task Padrao_lista_por_tipo_com_total_e_nao_aceita_linha_repetida()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, salary) = await CatsAsync(t, u.Id);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m), default);
        await Add(t).ExecuteAsync(u.Id, new(salary.Id, null, 4000m), default);

        var despesas = await Get(t).ExecuteAsync(u.Id, "expense", default);
        Assert.Equal(800m, despesas.Total);
        Assert.Equal(["Categoria inteira", market.Name], despesas.Categories.Single().Lines.Select(l => l.Subcategory ?? "Categoria inteira"));
        Assert.Equal(4000m, (await Get(t).ExecuteAsync(u.Id, "income", default)).Total);

        await Assert.ThrowsAsync<AlreadyExistsException>(() => Add(t).ExecuteAsync(u.Id, new(food.Id, null, 1m), default));
    }

    [Fact]
    public async Task Editar_e_excluir_item_do_padrao()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, _, _) = await CatsAsync(t, u.Id);
        var line = await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);

        await new UpdateTemplateItem(t.BudgetTemplate, t.Users).ExecuteAsync(u.Id, line.Id, 650m, default);
        Assert.Equal(650m, (await Get(t).ExecuteAsync(u.Id, "expense", default)).Total);

        await new DeleteTemplateItem(t.BudgetTemplate, t.Users).ExecuteAsync(u.Id, line.Id, default);
        Assert.Equal(0m, (await Get(t).ExecuteAsync(u.Id, "expense", default)).Total);
    }

    [Fact]
    public async Task Padrao_de_um_usuario_nao_e_visto_nem_alterado_por_outro()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@example.com", "529.982.247-25");
        var b = await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35");
        var (food, _, _) = await CatsAsync(t, a.Id);
        var line = await Add(t).ExecuteAsync(a.Id, new(food.Id, null, 500m), default);

        Assert.Equal(0m, (await Get(t).ExecuteAsync(b.Id, "expense", default)).Total);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            new DeleteTemplateItem(t.BudgetTemplate, t.Users).ExecuteAsync(b.Id, line.Id, default));
    }

    [Fact]
    public async Task Aplicar_padrao_cria_as_linhas_no_mes_incluindo_receitas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, salary) = await CatsAsync(t, u.Id);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m), default);
        await Add(t).ExecuteAsync(u.Id, new(salary.Id, null, 4000m), default);

        var r = await Apply(t).ExecuteAsync(u.Id, 2026, 12, default);

        Assert.Equal(new ApplyTemplateResult(3, 0), r);
        Assert.Equal(800m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default)).Totals.Planned);
        Assert.Equal(4000m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "income", default)).Totals.Planned);
        // Outros meses não são tocados.
        Assert.Equal(0m, (await Summary(t).ExecuteAsync(u.Id, 2027, 1, "expense", default)).Totals.Planned);
    }

    [Fact]
    public async Task Aplicar_padrao_mantem_o_que_o_mes_ja_tem_e_nao_duplica_ao_repetir()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, _) = await CatsAsync(t, u.Id);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m), default);
        // O mês já foi ajustado à mão: 650 em vez dos 500 do padrão.
        await CreateMonth(t).ExecuteAsync(u.Id, new(food.Id, null, 650m, 2026, 12), default);

        Assert.Equal(new ApplyTemplateResult(1, 1), await Apply(t).ExecuteAsync(u.Id, 2026, 12, default));
        Assert.Equal(950m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default)).Totals.Planned);
        Assert.Equal(new ApplyTemplateResult(0, 2), await Apply(t).ExecuteAsync(u.Id, 2026, 12, default));
    }

    [Fact]
    public async Task Alterar_o_padrao_depois_nao_muda_meses_ja_preenchidos()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, _, _) = await CatsAsync(t, u.Id);
        var line = await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);
        await Apply(t).ExecuteAsync(u.Id, 2026, 12, default);

        await new UpdateTemplateItem(t.BudgetTemplate, t.Users).ExecuteAsync(u.Id, line.Id, 900m, default);

        Assert.Equal(500m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default)).Totals.Planned);
        await Apply(t).ExecuteAsync(u.Id, 2027, 1, default);
        Assert.Equal(900m, (await Summary(t).ExecuteAsync(u.Id, 2027, 1, "expense", default)).Totals.Planned);
    }

    [Fact]
    public async Task Aplicar_padrao_vazio_nao_faz_nada()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        Assert.Equal(new ApplyTemplateResult(0, 0), await Apply(t).ExecuteAsync(u.Id, 2026, 12, default));
    }

    private static SaveMonthAsBudgetTemplate SaveFrom(TestDb t) => new(t.BudgetTemplate, t.Budgets, t.Users, t.Clock);

    [Fact]
    public async Task Salvar_mes_como_padrao_substitui_o_padrao_atual_pelo_mes()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, market, salary) = await CatsAsync(t, u.Id);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 100m), default); // padrão antigo
        await CreateMonth(t).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 11), default);
        await CreateMonth(t).ExecuteAsync(u.Id, new(food.Id, market.Id, 300m, 2026, 11), default);
        await CreateMonth(t).ExecuteAsync(u.Id, new(salary.Id, null, 4000m, 2026, 11), default);

        Assert.Equal(new SaveTemplateResult(3), await SaveFrom(t).ExecuteAsync(u.Id, 2026, 11, default));

        Assert.Equal(800m, (await Get(t).ExecuteAsync(u.Id, "expense", default)).Total);
        Assert.Equal(4000m, (await Get(t).ExecuteAsync(u.Id, "income", default)).Total);
        // E aplicar o padrão em outro mês reproduz novembro.
        await Apply(t).ExecuteAsync(u.Id, 2026, 12, default);
        Assert.Equal(800m, (await Summary(t).ExecuteAsync(u.Id, 2026, 12, "expense", default)).Totals.Planned);
        // Repetir não duplica as linhas do padrão.
        await SaveFrom(t).ExecuteAsync(u.Id, 2026, 11, default);
        Assert.Equal(800m, (await Get(t).ExecuteAsync(u.Id, "expense", default)).Total);
    }

    [Fact]
    public async Task Salvar_mes_sem_orcamento_como_padrao_mantem_o_padrao_existente()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var (food, _, _) = await CatsAsync(t, u.Id);
        await Add(t).ExecuteAsync(u.Id, new(food.Id, null, 500m), default);

        Assert.Equal(new SaveTemplateResult(0), await SaveFrom(t).ExecuteAsync(u.Id, 2026, 11, default));
        Assert.Equal(500m, (await Get(t).ExecuteAsync(u.Id, "expense", default)).Total);
    }
}
