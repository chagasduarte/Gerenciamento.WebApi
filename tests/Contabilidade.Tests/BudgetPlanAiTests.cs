using Contabilidade.Application.Ai;
using Contabilidade.Application.Budgets;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class BudgetPlanAiTests
{
    private sealed class ScriptedChat(params string[] replies) : IAiChat
    {
        private int _i;
        public bool KeepsDataLocal => true;
        public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];
        public Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct)
        {
            Calls.Add(messages.ToList());
            return Task.FromResult(replies[Math.Min(_i++, replies.Length - 1)]);
        }
    }

    private static SuggestBudgetPlan Suggest(TestDb t, IAiChat chat) => new(t.Users, t.Categories, chat);
    private static ReplaceExpenseTemplate Replace(TestDb t) => new(t.BudgetTemplate, t.Categories, t.Users, t.Clock);

    [Fact]
    public async Task Converte_percentuais_em_valores_casando_nomes_sem_acento_e_ignorando_o_que_nao_existe()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var chat = new ScriptedChat("""
            {"categorias":[{"nome":"moradia","percentual":30},{"nome":"ALIMENTACAO","percentual":15},
             {"nome":"Investimentos","percentual":20},{"nome":"Categoria Inventada","percentual":10}],"resumo":"Regra 50/30/20."}
            """);

        var r = await Suggest(t, chat).ExecuteAsync(u.Id, 5000m, default);

        // Maiores valores primeiro; a categoria inventada pela IA some.
        Assert.Equal(["Moradia", "Investimentos", "Alimentação"], r.Lines.Select(l => l.Name));
        Assert.Equal(1500m, r.Lines.Single(l => l.Name == "Moradia").Amount);
        Assert.Equal(750m, r.Lines.Single(l => l.Name == "Alimentação").Amount);
        Assert.Equal(1000m, r.Lines.Single(l => l.Name == "Investimentos").Amount);
        Assert.Equal(3250m, r.Total);
        Assert.Equal(1750m, r.Unallocated);
        Assert.Equal("Regra 50/30/20.", r.Summary);
    }

    [Fact]
    public async Task Soma_acima_de_100_e_reduzida_e_o_total_nunca_passa_da_renda()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var chat = new ScriptedChat("""{"categorias":[{"nome":"Moradia","percentual":60},{"nome":"Alimentação","percentual":50},{"nome":"Lazer","percentual":40}]}""");

        var r = await Suggest(t, chat).ExecuteAsync(u.Id, 3333.33m, default);

        Assert.True(r.Total <= 3333.33m);
        Assert.True(r.Unallocated >= 0m && r.Unallocated < 0.05m);
    }

    [Fact]
    public async Task Envia_a_ia_so_a_renda_e_as_categorias_de_despesa_sem_salario()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var chat = new ScriptedChat("""{"categorias":[{"nome":"Moradia","percentual":30}]}""");

        await Suggest(t, chat).ExecuteAsync(u.Id, 4200m, default);

        var prompt = chat.Calls.Single()[1].Text;
        Assert.Contains("4.200,00", prompt);
        Assert.Contains("- Moradia (essencial)", prompt);
        Assert.Contains("- Lazer (supérflua)", prompt);
        Assert.DoesNotContain("Salário", prompt);
        Assert.DoesNotContain("chagas@example.com", prompt);
    }

    [Fact]
    public async Task Resposta_invalida_pede_correcao_uma_vez_e_depois_falha_com_erro_amigavel()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        var chat = new ScriptedChat("não é json", """{"categorias":[{"nome":"Moradia","percentual":30}]}""");
        Assert.Single((await Suggest(t, chat).ExecuteAsync(u.Id, 3000m, default)).Lines);
        Assert.Equal(2, chat.Calls.Count);

        var bad = new ScriptedChat("""{"categorias":[{"nome":"Nada a ver","percentual":30}]}""");
        var ex = await Assert.ThrowsAsync<AiException>(() => Suggest(t, bad).ExecuteAsync(u.Id, 3000m, default));
        Assert.Equal(422, ex.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(99999999)]
    public async Task Renda_invalida_e_recusada_sem_chamar_a_ia(double income)
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var chat = new ScriptedChat("{}");
        await Assert.ThrowsAsync<DomainException>(() => Suggest(t, chat).ExecuteAsync(u.Id, (decimal)income, default));
        Assert.Empty(chat.Calls);
    }

    [Fact]
    public async Task Aceitar_a_sugestao_substitui_so_as_despesas_do_padrao_e_mantem_as_receitas()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var cats = await t.Categories.ListVisibleAsync(u.Id, default);
        var food = cats.Single(c => c.Name == "Alimentação");
        var home = cats.Single(c => c.Name == "Moradia");
        var salary = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(u.Id, new SaveCategoryCommand("Freela", "income", null, null), default);
        var add = new CreateTemplateItem(t.BudgetTemplate, t.Categories, t.Users, t.Clock);
        await add.ExecuteAsync(u.Id, new(food.Id, null, 100m), default);
        await add.ExecuteAsync(u.Id, new(salary.Id, null, 4000m), default);

        var r = await Replace(t).ExecuteAsync(u.Id, [new(home.Id, 1500m), new(food.Id, 700m)], default);

        Assert.Equal(2, r.Saved);
        var get = new GetBudgetTemplate(t.BudgetTemplate, t.Categories, t.Users);
        Assert.Equal(2200m, (await get.ExecuteAsync(u.Id, "expense", default)).Total);
        Assert.Equal(4000m, (await get.ExecuteAsync(u.Id, "income", default)).Total);
    }

    [Fact]
    public async Task Aceitar_recusa_lista_vazia_repetida_ou_categoria_de_receita()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var food = (await t.Categories.ListVisibleAsync(u.Id, default)).Single(c => c.Name == "Alimentação");
        var income = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(u.Id, new SaveCategoryCommand("Freela", "income", null, null), default);

        await Assert.ThrowsAsync<DomainException>(() => Replace(t).ExecuteAsync(u.Id, [], default));
        await Assert.ThrowsAsync<DomainException>(() => Replace(t).ExecuteAsync(u.Id, [new(food.Id, 1m), new(food.Id, 2m)], default));
        await Assert.ThrowsAsync<DomainException>(() => Replace(t).ExecuteAsync(u.Id, [new(income.Id, 1m)], default));
        await Assert.ThrowsAsync<DomainException>(() => Replace(t).ExecuteAsync(u.Id, [new(food.Id, 0m)], default));
    }
}

public class SystemCategoryTypeTests
{
    [Fact]
    public async Task Salario_do_sistema_e_categoria_de_entrada_e_nao_de_despesa()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var cats = await t.Categories.ListVisibleAsync(u.Id, default);

        var salario = Assert.Single(cats, c => c.Name == "Salário");
        Assert.Equal(Contabilidade.Domain.Categories.CategoryType.Income, salario.Type);
        Assert.DoesNotContain(cats.Where(c => c.Type == Contabilidade.Domain.Categories.CategoryType.Expense),
            c => c.Name.StartsWith("sal", StringComparison.OrdinalIgnoreCase));
    }

    private static string Fold(string name) => new string(name.Normalize(System.Text.NormalizationForm.FormD)
        .Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
        .ToArray()).ToLowerInvariant();

    [Fact]
    public async Task Categorias_de_sistema_nao_tem_nomes_repetidos_ignorando_maiusculas_e_acentos()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var system = (await t.Categories.ListVisibleAsync(u.Id, default)).Where(c => c.UserId is null).ToList();

        var repeated = system.GroupBy(c => Fold(c.Name)).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(repeated);
    }
}
