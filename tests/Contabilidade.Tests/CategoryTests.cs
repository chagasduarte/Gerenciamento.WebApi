using Contabilidade.Application.Categories;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class CategoryTests
{
    private static SaveCategoryCommand Cmd(string name, string type = "expense", string? color = "#ff0000", string? icon = "car-outline") =>
        new(name, type, color, icon);

    private static CreateCategory Create(TestDb t) => new(t.Categories, t.Users, t.Clock);
    private static ListCategories List(TestDb t) => new(t.Categories, t.Users);

    [Fact]
    public async Task Lista_traz_as_padrao_do_sistema_com_subcategorias_e_despesas_antes_de_receitas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Create(t).ExecuteAsync(u.Id, Cmd("Salário", "income"), default);
        await Create(t).ExecuteAsync(u.Id, Cmd("Pets"), default);

        var list = await List(t).ExecuteAsync(u.Id, default);

        Assert.Equal(11, list.Count);                                  // 9 padrão + 2 do usuário
        Assert.Equal("Income", list[^1].Type);                         // receitas por último
        Assert.Equal("Alimentação", list[0].Name);                     // ordem alfabética sem depender de acento
        Assert.Equal(["Restaurante / Delivery", "Supermercado"], list[0].Subcategories.Select(s => s.Name));
        Assert.True(list[0].IsSystem);
        Assert.False(list.Single(c => c.Name == "Pets").IsSystem);
    }

    [Fact]
    public async Task Cria_categoria_e_impede_nome_repetido_no_mesmo_tipo_sem_diferenciar_maiusculas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Create(t).ExecuteAsync(u.Id, Cmd("Pets"), default);

        await Assert.ThrowsAsync<AlreadyExistsException>(() => Create(t).ExecuteAsync(u.Id, Cmd("  pets "), default));
        var receita = await Create(t).ExecuteAsync(u.Id, Cmd("Pets", "income"), default); // outro tipo: pode
        Assert.Equal("Income", receita.Type);
    }

    [Fact]
    public async Task Cor_icone_e_tipo_invalidos_sao_recusados_e_vazios_viram_padrao()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("A", color: "vermelho"), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("B", icon: "Car Outline!"), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("C", "outro"), default));
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id, Cmd("  "), default));

        var ok = await Create(t).ExecuteAsync(u.Id, Cmd("D", color: null, icon: null), default);
        Assert.Equal("#3880ff", ok.Color);
        Assert.Equal("pricetag-outline", ok.Icon);
    }

    [Fact]
    public async Task Categoria_padrao_nao_pode_ser_alterada_nem_excluida_e_a_de_outro_usuario_nao_existe()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var outro = await t.AddRegisteredUserAsync("outro@example.com", "111.444.777-35");
        var alheia = await Create(t).ExecuteAsync(outro.Id, Cmd("Segredo"), default);
        var system = SystemCatalog.CategoryId(1);

        await Assert.ThrowsAsync<ForbiddenException>(() => new UpdateCategory(t.Categories, t.Users).ExecuteAsync(u.Id, system, Cmd("X"), default));
        await Assert.ThrowsAsync<ForbiddenException>(() => new DeleteCategory(t.Categories, t.Users).ExecuteAsync(u.Id, system, default));
        await Assert.ThrowsAsync<NotFoundException>(() => new UpdateCategory(t.Categories, t.Users).ExecuteAsync(u.Id, alheia.Id, Cmd("X"), default));
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteCategory(t.Categories, t.Users).ExecuteAsync(u.Id, Guid.NewGuid(), default));

        var lista = await List(t).ExecuteAsync(u.Id, default);
        Assert.DoesNotContain(lista, c => c.Name == "Segredo");
    }

    [Fact]
    public async Task Atualiza_categoria_propria()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var c = await Create(t).ExecuteAsync(u.Id, Cmd("Pets"), default);

        var updated = await new UpdateCategory(t.Categories, t.Users)
            .ExecuteAsync(u.Id, c.Id, Cmd("Animais", "income", "#00ff00", "paw-outline"), default);

        Assert.Equal(("Animais", "Income", "#00ff00", "paw-outline"), (updated.Name, updated.Type, updated.Color, updated.Icon));
    }

    [Fact]
    public async Task Subcategoria_pode_ser_criada_sob_categoria_padrao_e_nao_repete_nome()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var create = new CreateSubcategory(t.Categories, t.Users, t.Clock);
        var food = SystemCatalog.CategoryId(1);

        var sub = await create.ExecuteAsync(u.Id, food, new("Padaria", "#aabbcc", "cafe-outline"), default);

        Assert.False(sub.IsSystem);
        await Assert.ThrowsAsync<AlreadyExistsException>(() => create.ExecuteAsync(u.Id, food, new("padaria", null, null), default));
        var list = await List(t).ExecuteAsync(u.Id, default);
        Assert.Contains("Padaria", list.Single(c => c.Id == food).Subcategories.Select(s => s.Name));

        // subcategoria padrão: somente leitura
        var systemSub = SystemCatalog.SubcategoryId(8);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new UpdateSubcategory(t.Categories, t.Users).ExecuteAsync(u.Id, systemSub, new("X", null, null), default));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new DeleteSubcategory(t.Categories, t.Users).ExecuteAsync(u.Id, systemSub, default));
    }

    [Fact]
    public async Task Subcategoria_so_pode_ficar_sob_categoria_visivel_ao_usuario()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var outro = await t.AddRegisteredUserAsync("outro@example.com", "111.444.777-35");
        var alheia = await Create(t).ExecuteAsync(outro.Id, Cmd("Segredo"), default);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            new CreateSubcategory(t.Categories, t.Users, t.Clock).ExecuteAsync(u.Id, alheia.Id, new("X", null, null), default));
    }

    [Fact]
    public async Task Excluir_categoria_apaga_as_subcategorias_e_deixa_os_lancamentos_sem_categoria()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var cat = await Create(t).ExecuteAsync(u.Id, Cmd("Pets"), default);
        var sub = await new CreateSubcategory(t.Categories, t.Users, t.Clock).ExecuteAsync(u.Id, cat.Id, new("Ração", null, null), default);
        var tx = Transaction.Create(u.Id, TransactionType.Expense, "Ração", 50, new DateOnly(2027, 1, 5), null,
            TransactionStatus.Paid, null, null, null, DateTime.UtcNow, cat.Id, sub.Id);
        await t.Transactions.AddRangeAsync([tx], default);
        await t.Transactions.SaveChangesAsync(default);

        await new DeleteCategory(t.Categories, t.Users).ExecuteAsync(u.Id, cat.Id, default);

        t.Db.ChangeTracker.Clear();
        var list = await List(t).ExecuteAsync(u.Id, default);
        Assert.DoesNotContain(list, c => c.Id == cat.Id);
        var saved = t.Db.Transactions.Single(x => x.Id == tx.Id);
        Assert.Null(saved.CategoryId);
        Assert.Null(saved.SubcategoryId);
        Assert.Empty(t.Db.Subcategories.Where(s => s.CategoryId == cat.Id));
    }

    [Fact]
    public async Task Resumo_do_mes_mostra_o_nome_da_subcategoria_ou_da_categoria()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        Transaction Tx(string d, Guid? cat, Guid? sub) => Transaction.Create(u.Id, TransactionType.Expense, d, 10,
            new DateOnly(2027, 2, 5), null, TransactionStatus.Paid, null, null, null, DateTime.UtcNow, cat, sub);
        await t.Transactions.AddRangeAsync([
            Tx("com sub", SystemCatalog.CategoryId(1), SystemCatalog.SubcategoryId(8)),
            Tx("so categoria", SystemCatalog.CategoryId(2), null),
            Tx("sem nada", null, null)], default);
        await t.Transactions.SaveChangesAsync(default);

        var s = await new Contabilidade.Application.Dashboard.GetMonthSummary(t.Transactions, t.Users, t.Categories, new Contabilidade.Application.Transactions.RecurrenceWindow(t.Transactions, t.Clock), t.Accounts)
            .ExecuteAsync(u.Id, 2027, 2, new DateOnly(2027, 2, 10), default);

        var byDesc = s.Expenses.ToDictionary(e => e.Description, e => e.Category);
        Assert.Equal("Supermercado", byDesc["com sub"]);
        Assert.Equal("Moradia", byDesc["so categoria"]);
        Assert.Null(byDesc["sem nada"]);
    }
}
