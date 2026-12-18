using Contabilidade.Application.Insights;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class SavingsTipsTests
{
    // Relógio do teste: 15/12/2026 → último mês fechado = novembro/2026; base = ago, set e out.
    private static readonly Guid Food = SystemCatalog.CategoryId(1);
    private static readonly Guid Leisure = SystemCatalog.CategoryId(6);

    private static async Task Add(TestDb t, Guid u, string type, string description, decimal amount, DateOnly date, Guid? category = null) =>
        await new CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(u, new(type, description, amount, date, "paid", category, null, null, null, null), default);

    private static GetSavingsTips Tips(TestDb t) => new(t.Transactions, t.Categories, t.Accounts, t.Investments, t.Users, t.Clock, t.Goals);

    [Fact]
    public async Task Sem_despesas_no_ultimo_mes_fechado_pede_dados()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var r = await Tips(t).ExecuteAsync(u, default);

        Assert.False(r.HasEnoughData);
        Assert.Contains(r.Tips, x => x.Id == "sem-dados");
    }

    [Fact]
    public async Task Categoria_que_subiu_acima_da_media_vira_alerta_com_a_economia_possivel()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        foreach (var m in new[] { 8, 9, 10 }) await Add(t, u, "expense", "Mercado", 500m, new(2026, m, 10), Food);
        await Add(t, u, "expense", "Mercado", 1000m, new(2026, 11, 10), Food); // dobrou
        await Add(t, u, "income", "Salário", 5000m, new(2026, 11, 5));

        var r = await Tips(t).ExecuteAsync(u, default);

        var tip = Assert.Single(r.Tips, x => x.Id.StartsWith("sobe:"));
        Assert.Equal("alert", tip.Severity);
        Assert.Equal(500m, tip.MonthlySaving); // 1.000 − média de 500
        Assert.Contains("100%", tip.Title);
        Assert.Equal(1000m, r.Expenses);
        Assert.Equal(0.8m, r.SavingRate);
    }

    [Fact]
    public async Task Supérfluos_acima_de_10_por_cento_da_renda_geram_dica()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 4000m, new(2026, 11, 5));
        await Add(t, u, "expense", "Cinema e jogos", 800m, new(2026, 11, 12), Leisure); // 20% da renda

        var r = await Tips(t).ExecuteAsync(u, default);

        var tip = Assert.Single(r.Tips, x => x.Id == "superfluos");
        Assert.Equal(800m - 4000m * 0.08m, tip.MonthlySaving);
    }

    [Fact]
    public async Task Juros_e_tarifas_somam_os_seis_meses_e_pix_nao_vira_assinatura()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        foreach (var m in new[] { 7, 8, 9, 10, 11 })
        {
            await Add(t, u, "expense", "Pagamento de tarifa pacote", 59.90m, new(2026, m, 5));
            await Add(t, u, "expense", "Pix enviado Maria Silva", 300m, new(2026, m, 6)); // recorrente, mas é PIX
            await Add(t, u, "expense", "Netflix", 39.90m, new(2026, m, 7));
        }

        var r = await Tips(t).ExecuteAsync(u, default);

        var fees = Assert.Single(r.Tips, x => x.Id == "juros-tarifas");
        Assert.Equal(59.90m * 5, fees.MonthlySaving * 6);
        var subs = Assert.Single(r.Tips, x => x.Id == "assinaturas");
        Assert.Equal(39.90m, subs.MonthlySaving);
        Assert.DoesNotContain(subs.Facts, f => f.Label.Contains("Pix", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Gastar_mais_que_ganhar_e_reserva_baixa_geram_alertas_e_dados_sao_isolados()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var b = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;
        await Add(t, a, "income", "Salário", 2000m, new(2026, 11, 5));
        await Add(t, a, "expense", "Aluguel e contas", 3000m, new(2026, 11, 8), Food);
        await new Contabilidade.Application.Wealth.CreateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(a, new("Corrente", "checking", 500m), default);

        var ra = await Tips(t).ExecuteAsync(a, default);
        var rb = await Tips(t).ExecuteAsync(b, default);

        Assert.Equal("alert", ra.Tips.Single(x => x.Id == "poupanca").Severity);
        Assert.Equal("alert", ra.Tips.Single(x => x.Id == "reserva").Severity); // 500 cobre menos de 1 mês
        Assert.False(rb.HasEnoughData);
    }

    [Fact]
    public async Task Transferencia_entre_contas_fatura_aplicacao_e_emprestimo_recebido_nao_contam()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id; // nome cadastrado: "Chagas Duarte"
        await Add(t, u, "income", "Salário", 5000m, new(2026, 11, 5));
        await Add(t, u, "income", "Pix recebido - Francisco Das Chagas Duarte Rodrigues", 3600m, new(2026, 11, 6)); // própria conta
        await Add(t, u, "income", "ENTRADA CREDITO CONSIGNADO", 7000m, new(2026, 11, 7));                          // empréstimo
        await Add(t, u, "income", "RESGATE CDB DI", 2800m, new(2026, 11, 8));                                      // investimento
        await Add(t, u, "expense", "PIX ENVIADO FRANCISCO DAS CHAGAS DUARTE RODRIGUES", 3600m, new(2026, 11, 6), Food);
        await Add(t, u, "expense", "Pagamento Fatura - FRANCISCO", 2181m, new(2026, 11, 9), Food);
        await Add(t, u, "expense", "APLICAÇÃO APLICACAO GLOBDINFIC", 1541m, new(2026, 11, 10), Food);
        await Add(t, u, "expense", "Mercado do mês", 900m, new(2026, 11, 11), Food);

        var r = await Tips(t).ExecuteAsync(u, default);

        Assert.Equal(5000m, r.Income);
        Assert.Equal(900m, r.Expenses);
    }

    [Fact]
    public async Task Aumento_causado_por_um_unico_lancamento_grande_nao_vira_dica()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        foreach (var m in new[] { 8, 9, 10 }) await Add(t, u, "expense", "Mercado", 100m, new(2026, m, 10), Food);
        await Add(t, u, "expense", "Mercado", 100m, new(2026, 11, 10), Food);
        await Add(t, u, "expense", "Compra grande única", 2000m, new(2026, 11, 12), Food); // pontual

        var r = await Tips(t).ExecuteAsync(u, default);

        Assert.DoesNotContain(r.Tips, x => x.Id.StartsWith("sobe:"));
    }

    [Fact]
    public async Task Palavra_dentro_de_outra_nao_conta_como_tarifa()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "expense", "COMPRA DÉBITO AMORA COSMETICOS LTDA", 400m, new(2026, 11, 10), Food); // "amora" ≠ "mora"
        await Add(t, u, "expense", "Pagamento de tarifa pacote", 60m, new(2026, 11, 11));

        var r = await Tips(t).ExecuteAsync(u, default);

        var fees = Assert.Single(r.Tips, x => x.Id == "juros-tarifas");
        Assert.Equal(10m, fees.MonthlySaving); // só os 60 da tarifa: 60 / 6
        Assert.DoesNotContain(fees.Facts, f => f.Label.Contains("AMORA"));
    }

    private static async Task<Contabilidade.Application.Goals.GoalDto> AddGoal(TestDb t, Guid u, string name, decimal target, decimal plan) =>
        await new Contabilidade.Application.Goals.CreateGoal(t.Goals, t.Users, t.Clock)
            .ExecuteAsync(u, new(name, "Viagem", target, plan, 0m, new DateOnly(2027, 12, 15)), default);

    [Fact]
    public async Task Objetivo_abaixo_do_ritmo_e_objetivo_em_dia_geram_dicas_diferentes()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 5000m, new(2026, 11, 5));
        await Add(t, u, "expense", "Mercado", 800m, new(2026, 11, 10), Food);
        await AddGoal(t, u, "Viagem", 12_000m, 100m);                       // precisa de 1.000/mês, plano de 100
        var ok = await AddGoal(t, u, "Reserva", 12_000m, 1_000m);
        var coll = new Contabilidade.Application.Goals.GoalCollection(t.Transactions, t.Clock);
        await new Contabilidade.Application.Goals.StartGoalCollection(t.Goals, t.Transactions, t.Users, t.Clock, coll).ExecuteAsync(u, ok.Id, null, null, default);

        var r = await Tips(t).ExecuteAsync(u, default);

        var behind = Assert.Single(r.Tips, x => x.Id.StartsWith("objetivo:"));
        Assert.Equal("attention", behind.Severity);
        Assert.Contains("Viagem", behind.Title);
        Assert.Equal(900m, behind.MonthlySaving);
        Assert.Contains(r.Tips, x => x.Id == "objetivos-ok" && x.Severity == "good");
    }

    [Fact]
    public async Task Dinheiro_guardado_em_objetivos_nao_e_despesa_e_aparece_na_poupanca()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Add(t, u, "income", "Salário", 5000m, new(2026, 11, 5));
        await Add(t, u, "expense", "Mercado", 1000m, new(2026, 11, 10), Food);
        var goal = await AddGoal(t, u, "Viagem", 12_000m, 500m);
        var saved = Transaction.ForGoal(u, goal.Id, "Viagem", 500m, new(2026, 11, 20), SystemCatalog.CategoryId(8), DateTime.UtcNow);
        saved.MarkPaid();
        await t.Transactions.AddRangeAsync([saved], default);
        await t.Transactions.SaveChangesAsync(default);

        var r = await Tips(t).ExecuteAsync(u, default);

        Assert.Equal(1000m, r.Expenses); // os R$ 500 do objetivo não entram nas despesas
        var saving = Assert.Single(r.Tips, x => x.Id == "poupanca");
        Assert.Contains(saving.Facts, f => f.Label == "Guardado em objetivos" && f.Value.Contains("500"));
    }
}
