using Contabilidade.Application.Goals;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

public class GoalCollectionTests
{
    // Hoje nos testes: 2026-12-15 (FixedClock).
    private static GoalCollection Coll(TestDb t) => new(t.Transactions, t.Clock);
    private static CreateGoal Create(TestDb t) => new(t.Goals, t.Users, t.Clock);
    private static StartGoalCollection Start(TestDb t) => new(t.Goals, t.Transactions, t.Users, t.Clock, Coll(t));
    private static PauseGoalCollection Pause(TestDb t) => new(t.Goals, t.Transactions, t.Users, t.Clock, Coll(t));
    private static SettleTransaction Settle(TestDb t) =>
        new(t.Transactions, t.Categories, t.Cards, t.Users, new RecurrenceWindow(t.Transactions, t.Clock), t.Clock, t.Goals, Coll(t));
    private static SaveGoalCommand Save(decimal target = 12_000m, decimal? plan = 1_000m, decimal? saved = 2_000m, string deadline = "2027-12-15") =>
        new("Viagem", "Viagem", target, plan, saved, DateOnly.Parse(deadline));

    private static async Task<List<Transaction>> GoalTx(TestDb t, Guid user) =>
        (await t.Transactions.ListRangeAsync(user, new(2026, 1, 1), new(2032, 1, 1), default)).Where(x => x.GoalId is not null).OrderBy(x => x.Date).ToList();

    private static async Task<(Guid User, GoalDto Goal)> Setup(TestDb t, SaveGoalCommand? cmd = null)
    {
        var u = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        return (u, await Create(t).ExecuteAsync(u, cmd ?? Save(), default));
    }

    [Fact]
    public async Task Iniciar_gera_uma_saida_pendente_por_mes_ate_cobrir_o_que_falta()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t); // faltam 10.000; plano de 1.000/mês

        var started = await Start(t).ExecuteAsync(u, g.Id, null, 20, default);

        var list = await GoalTx(t, u);
        Assert.Equal(10, list.Count);
        Assert.All(list, x => Assert.Equal((TransactionType.Expense, TransactionStatus.Pending, 1000m), (x.Type, x.Status, x.Amount)));
        Assert.All(list, x => Assert.Equal(g.Id, x.GoalId));
        Assert.All(list, x => Assert.Equal(Contabilidade.Domain.Categories.SystemCatalog.CategoryId(8), x.CategoryId));
        Assert.Equal(new DateOnly(2026, 12, 20), list[0].Date);
        Assert.Equal(new DateOnly(2027, 9, 20), list[^1].Date);
        Assert.Equal("Objetivo: Viagem", list[0].Description);
        Assert.Equal((true, 1000m, 20, 10, (DateOnly?)new DateOnly(2026, 12, 20)), (started.Collecting, started.CollectingAmount, started.CollectingDay, started.PendingCount, started.NextDueDate));
    }

    [Fact]
    public async Task Dia_padrao_e_5_e_ultima_saida_nao_passa_da_meta_nem_do_prazo()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t, Save(target: 2_500m, plan: 1_000m, saved: 0m)); // 1.000 + 1.000 + 500

        await Start(t).ExecuteAsync(u, g.Id, null, null, default);

        var list = await GoalTx(t, u);
        Assert.Equal(new[] { 1000m, 1000m, 500m }, list.Select(x => x.Amount));
        Assert.Equal(new DateOnly(2027, 1, 5), list[0].Date); // dia 5 de dezembro já passou
    }

    [Fact]
    public async Task Sem_plano_usa_o_valor_necessario_por_mes_e_iniciar_de_novo_nao_duplica()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t, Save(target: 12_000m, plan: 0m, saved: 0m));

        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);

        var list = await GoalTx(t, u);
        Assert.Equal(12, list.Count);
        Assert.Equal(12_000m, list.Sum(x => x.Amount));
        Assert.All(list, x => Assert.Equal(1000m, x.Amount)); // 12.000 em 12 meses
    }

    [Fact]
    public async Task Pagar_soma_o_valor_real_no_guardado_e_pausar_remove_so_as_pendentes()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t);
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);
        var first = (await GoalTx(t, u))[0];

        await Settle(t).ExecuteAsync(u, first.Id, 900m, default); // valor real menor que o programado

        Assert.Equal(2_900m, (await t.Goals.GetAsync(g.Id, u, default))!.SavedAmount);

        var paused = await Pause(t).ExecuteAsync(u, g.Id, default);

        Assert.False(paused.Collecting);
        Assert.Equal(0, paused.PendingCount);
        var left = await GoalTx(t, u);
        var only = Assert.Single(left);
        Assert.Equal((TransactionStatus.Paid, 900m, (decimal?)1000m), (only.Status, only.Amount, only.PlannedAmount));
        Assert.Equal(2_900m, (await t.Goals.GetAsync(g.Id, u, default))!.SavedAmount);
    }

    [Fact]
    public async Task Atingir_a_meta_pagando_encerra_a_arrecadacao()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t, Save(target: 1_500m, plan: 1_000m, saved: 0m)); // 1.000 + 500
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);

        foreach (var tx in await GoalTx(t, u)) await Settle(t).ExecuteAsync(u, tx.Id, null, default);

        var goal = (await t.Goals.GetAsync(g.Id, u, default))!;
        Assert.Equal((1_500m, false), (goal.SavedAmount, goal.Collecting));
        Assert.Empty(await t.Transactions.ListPendingForGoalAsync(u, g.Id, default));
    }

    [Fact]
    public async Task Editar_a_meta_recalcula_as_pendentes()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t);
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);

        var edited = await new UpdateGoal(t.Goals, t.Users, t.Clock, Coll(t), t.Transactions)
            .ExecuteAsync(u, g.Id, Save(target: 6_000m), default); // faltam 4.000

        Assert.Equal(4, (await GoalTx(t, u)).Count);
        Assert.Equal(4, edited.PendingCount);
    }

    [Fact]
    public async Task Excluir_o_objetivo_remove_as_pendentes_e_mantem_as_pagas()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t);
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);
        var paid = (await GoalTx(t, u))[0];
        await Settle(t).ExecuteAsync(u, paid.Id, null, default);

        await new DeleteGoal(t.Goals, t.Users, Coll(t)).ExecuteAsync(u, g.Id, default);

        var left = (await t.Transactions.ListRangeAsync(u, new(2026, 1, 1), new(2032, 1, 1), default))
            .Where(x => x.Description.StartsWith("Objetivo:")).ToList();
        var only = Assert.Single(left);
        Assert.Equal(TransactionStatus.Paid, only.Status);
    }

    [Fact]
    public async Task Saida_de_objetivo_paga_nao_pode_ser_excluida_nem_editada_e_pendente_nao_vira_paga_por_edicao()
    {
        using var t = new TestDb();
        var (u, g) = await Setup(t);
        await Start(t).ExecuteAsync(u, g.Id, null, 20, default);
        var list = await GoalTx(t, u);
        await Settle(t).ExecuteAsync(u, list[0].Id, null, default);
        var del = new DeleteTransaction(t.Transactions, t.Categories, t.Cards, t.Users);
        var upd = new UpdateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);

        await Assert.ThrowsAsync<DomainException>(() => del.ExecuteAsync(u, list[0].Id, default));
        await Assert.ThrowsAsync<DomainException>(() =>
            upd.ExecuteAsync(u, list[1].Id, new("expense", "Objetivo: Viagem", 1000m, list[1].Date, "paid", null, null), default));

        await del.ExecuteAsync(u, list[1].Id, default); // pendente pode ser apagada à mão
        Assert.Equal(8, (await t.Transactions.ListPendingForGoalAsync(u, g.Id, default)).Count);
    }

    [Fact]
    public async Task Validacoes_e_isolamento_entre_usuarios()
    {
        using var t = new TestDb();
        var (a, g) = await Setup(t);
        var b = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;

        await Assert.ThrowsAsync<NotFoundException>(() => Start(t).ExecuteAsync(b, g.Id, null, null, default));
        await Assert.ThrowsAsync<NotFoundException>(() => Pause(t).ExecuteAsync(b, g.Id, default));
        await Assert.ThrowsAsync<DomainException>(() => Start(t).ExecuteAsync(a, g.Id, 0m, null, default));
        await Assert.ThrowsAsync<DomainException>(() => Start(t).ExecuteAsync(a, g.Id, 100m, 40, default));
        var expired = await Create(t).ExecuteAsync(a, Save(deadline: "2026-12-10"), default);
        await Assert.ThrowsAsync<DomainException>(() => Start(t).ExecuteAsync(a, expired.Id, null, null, default));
        var done = await Create(t).ExecuteAsync(a, Save(target: 1_000m, saved: 1_000m), default);
        await Assert.ThrowsAsync<DomainException>(() => Start(t).ExecuteAsync(a, done.Id, null, null, default));
        Assert.Empty(await GoalTx(t, a));
    }
}
