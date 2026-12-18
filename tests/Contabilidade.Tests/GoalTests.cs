using System.Text.Json;
using Contabilidade.Application.Goals;
using Contabilidade.Application.Legacy;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class GoalTests
{
    // Hoje nos testes: 2026-12-15 (FixedClock).
    private static CreateGoal Create(TestDb t) => new(t.Goals, t.Users, t.Clock);
    private static GoalCollection Coll(TestDb t) => new(t.Transactions, t.Clock);
    private static ListGoals List(TestDb t) => new(t.Goals, t.Transactions, t.Users, t.Clock);
    private static UpdateGoal Upd(TestDb t) => new(t.Goals, t.Users, t.Clock, Coll(t), t.Transactions);
    private static ContributeToGoal Contrib(TestDb t) => new(t.Goals, t.Users, t.Clock, Coll(t), t.Transactions);
    private static DeleteGoal Del(TestDb t) => new(t.Goals, t.Users, Coll(t));

    private static SaveGoalCommand Save(decimal target = 12_000m, decimal? plan = 1_000m, decimal? saved = 2_000m, string deadline = "2027-12-15") =>
        new("Viagem", "Viagem", target, plan, saved, DateOnly.Parse(deadline));

    [Fact]
    public async Task Calcula_progresso_restante_meses_e_valor_mensal_necessario()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = await Create(t).ExecuteAsync(u.Id, Save(), default);

        Assert.Equal(16.67m, g.ProgressPercent);
        Assert.Equal(10_000m, g.RemainingAmount);
        Assert.Equal(12, g.MonthsRemaining);
        Assert.Equal(833.33m, g.MonthlyNeeded);
    }

    [Theory]
    [InlineData("2027-01-14", 0)]  // falta menos de um mês inteiro
    [InlineData("2027-01-15", 1)]
    [InlineData("2026-12-20", 0)]
    [InlineData("2026-11-01", 0)]  // prazo passado nunca fica negativo
    public async Task Meses_restantes_sao_inteiros_e_nunca_negativos(string deadline, int months)
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = await Create(t).ExecuteAsync(u.Id, Save(deadline: deadline), default);

        Assert.Equal(months, g.MonthsRemaining);
        Assert.Equal(months == 0, g.MonthlyNeeded is null);
    }

    [Fact]
    public async Task Meta_atingida_passa_de_cem_por_cento_sem_restante()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = await Create(t).ExecuteAsync(u.Id, Save(target: 1_000m, saved: 1_500m), default);

        Assert.Equal(150m, g.ProgressPercent);
        Assert.Equal(0m, g.RemainingAmount);
    }

    [Theory]
    [InlineData("", "Viagem", 100, 0, 0)]
    [InlineData("Casa", "", 100, 0, 0)]
    [InlineData("Casa", "Imóvel", 0, 0, 0)]
    [InlineData("Casa", "Imóvel", 100, -1, 0)]
    [InlineData("Casa", "Imóvel", 100, 0, -1)]
    public async Task Objetivo_invalido_e_recusado(string name, string type, decimal target, decimal plan, decimal saved)
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        await Assert.ThrowsAsync<DomainException>(() => Create(t).ExecuteAsync(u.Id,
            new(name, type, target, plan, saved, new DateOnly(2027, 1, 1)), default));
    }

    [Fact]
    public async Task Guardar_dinheiro_soma_ao_acumulado_e_valida_o_aporte()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = await Create(t).ExecuteAsync(u.Id, Save(), default);
        var contribute = Contrib(t);

        var after = await contribute.ExecuteAsync(u.Id, g.Id, 500.50m, default);
        Assert.Equal(2_500.50m, after.SavedAmount);

        await Assert.ThrowsAsync<DomainException>(() => contribute.ExecuteAsync(u.Id, g.Id, 0m, default));
        await Assert.ThrowsAsync<DomainException>(() => contribute.ExecuteAsync(u.Id, g.Id, -5m, default));
        await Assert.ThrowsAsync<DomainException>(() => contribute.ExecuteAsync(u.Id, g.Id, 10.005m, default));
        await Assert.ThrowsAsync<DomainException>(() => contribute.ExecuteAsync(u.Id, g.Id, 9_999_999_999m, default));
        Assert.Equal(2_500.50m, (await List(t).ExecuteAsync(u.Id, default)).Single().SavedAmount);
    }

    [Fact]
    public async Task Editar_mantem_plano_e_guardado_quando_omitidos_e_excluir_remove()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var g = await Create(t).ExecuteAsync(u.Id, Save(), default);

        var edited = await Upd(t).ExecuteAsync(u.Id, g.Id,
            new("Viagem Nordeste", "Viagem", 15_000m, null, null, new DateOnly(2028, 1, 15)), default);
        Assert.Equal("Viagem Nordeste", edited.Name);
        Assert.Equal(1_000m, edited.MonthlyPlan);
        Assert.Equal(2_000m, edited.SavedAmount);

        await Del(t).ExecuteAsync(u.Id, g.Id, default);
        Assert.Empty(await List(t).ExecuteAsync(u.Id, default));
    }

    [Fact]
    public async Task Objetivo_de_outro_usuario_responde_nao_encontrado_e_a_lista_e_isolada()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync();
        var b = await t.AddRegisteredUserAsync("outra@example.com", "111.444.777-35");
        var g = await Create(t).ExecuteAsync(a.Id, Save(), default);

        await Assert.ThrowsAsync<NotFoundException>(() => Contrib(t).ExecuteAsync(b.Id, g.Id, 10m, default));
        await Assert.ThrowsAsync<NotFoundException>(() => Upd(t).ExecuteAsync(b.Id, g.Id, Save(), default));
        await Assert.ThrowsAsync<NotFoundException>(() => Del(t).ExecuteAsync(b.Id, g.Id, default));
        Assert.Empty(await List(t).ExecuteAsync(b.Id, default));
    }

    [Fact]
    public async Task Importacao_legada_traz_objetivos_uma_unica_vez()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var json = $$"""
        {"user":{"id":1,"email":"{{u.Email.Value}}","nome":"x"},"cards":[],"transactions":[],
         "goals":[{"id":7,"nome":"Reserva","tipo":"Reserva de emergência","valor_objetivo":6000.00,"valor_mensal":500.00,"valor_acumulado":1200.00,"data_final":"2027-06-30"}]}
        """;
        var importer = new ImportLegacyData(t.Users, t.Cards, t.Transactions, t.Categories, t.Budgets, t.Goals, t.Loans, t.Clock);
        var data = JsonSerializer.Deserialize<LegacyExport>(json)!;

        Assert.Equal(1, (await importer.ExecuteAsync(data, null, default)).GoalsImported);
        Assert.Equal(0, (await importer.ExecuteAsync(data, null, default)).GoalsImported);
        var goal = Assert.Single(await List(t).ExecuteAsync(u.Id, default));
        Assert.Equal(1_200m, goal.SavedAmount);
        Assert.Equal("Reserva de emergência", goal.Type);
    }
}
