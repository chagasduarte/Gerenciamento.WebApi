using Contabilidade.Application.Ai;
using Contabilidade.Application.Cards;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Dashboard;
using Contabilidade.Application.Transactions;

namespace Contabilidade.Tests;

public class AgentTests
{
    private sealed class ScriptedChat(bool local, params string[] replies) : IAiChat
    {
        private int _i;
        public bool KeepsDataLocal => local;
        public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];
        public Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct)
        {
            Calls.Add(messages.ToList());
            return Task.FromResult(replies[Math.Min(_i++, replies.Length - 1)]);
        }
    }

    private static AskAgent Agent(TestDb t, IAiChat chat)
    {
        var window = new RecurrenceWindow(t.Transactions, t.Clock);
        return new(t.Users, chat, t.Clock,
            new ListMonthTransactions(t.Transactions, t.Categories, t.Cards, t.Users, window, t.Clock),
            new GetMonthSummary(t.Transactions, t.Users, t.Categories, window, t.Accounts),
            new ListCards(t.Cards, t.Users, t.Transactions),
            new ListCategories(t.Categories, t.Users),
            new Contabilidade.Application.Wealth.ListAccounts(t.Accounts, t.Users),
            new Contabilidade.Application.Wealth.ListInvestments(t.Investments, t.Users),
            new Contabilidade.Application.Wealth.GetNetWorth(t.Accounts, t.Investments, t.Loans, t.Users),
            new Contabilidade.Application.Insights.GetSavingsTips(t.Transactions, t.Categories, t.Accounts, t.Investments, t.Users, t.Clock, t.Goals),
            new Contabilidade.Application.Goals.ListGoals(t.Goals, t.Transactions, t.Users, t.Clock));
    }

    private static Task Seed(TestDb t, Guid user, string desc, decimal amount) =>
        new CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(user, new("expense", desc, amount, new DateOnly(2026, 12, 10), "paid", null, null, null, null, null), default);

    [Fact]
    public async Task Consulta_ferramenta_e_responde_com_os_dados_do_proprio_usuario()
    {
        using var t = new TestDb();
        var me = (await t.AddRegisteredUserAsync("eu@example.com", "11144477735")).Id;
        var other = (await t.AddRegisteredUserAsync("outro@example.com", "52998224725")).Id;
        await Seed(t, me, "Mercado", 230m);
        await Seed(t, other, "SEGREDO-DO-OUTRO", 999m);
        var chat = new ScriptedChat(true, """{"tool":"listar_lancamentos","args":{"year":2026,"month":12}}""", """{"answer":"Você gastou R$ 230,00."}""");

        var reply = await Agent(t, chat).ExecuteAsync(me, "quanto gastei este mês?", null, default);

        Assert.Equal("Você gastou R$ 230,00.", reply.Answer);
        Assert.Null(reply.Suggestion);
        var toolResult = chat.Calls[1][^1].Text;
        Assert.Contains("Mercado", toolResult);
        Assert.DoesNotContain("SEGREDO-DO-OUTRO", toolResult);
        Assert.Single(await t.Transactions.ListMonthAsync(me, 2026, 12, default)); // nada foi gravado
    }

    [Fact]
    public async Task Propor_devolve_sugestao_sem_gravar()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var chat = new ScriptedChat(true, """{"propose":{"tipo":"saida","descricao":"Uber","valor":32.9,"categoria":"Transporte","data":"2026-12-15"},"answer":"Preparei."}""");

        var reply = await Agent(t, chat).ExecuteAsync(u, "uber 32,90 hoje", null, default);

        Assert.Equal("Uber", reply.Suggestion!.Description);
        Assert.Empty(await t.Transactions.ListMonthAsync(u, 2026, 12, default));
    }

    [Fact]
    public async Task So_roda_com_ia_local()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var ex = await Assert.ThrowsAsync<AiException>(() => Agent(t, new ScriptedChat(false, "{}")).ExecuteAsync(u, "oi", null, default));
        Assert.Equal("IA_AGENTE_INDISPONIVEL", ex.Code);
    }

    [Fact]
    public async Task Ferramenta_invalida_vira_erro_para_o_modelo_e_texto_puro_vira_resposta()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var chat = new ScriptedChat(true, """{"tool":"apagar_tudo","args":{}}""", "Não encontrei essa ferramenta, mas posso ajudar.");

        var reply = await Agent(t, chat).ExecuteAsync(u, "apague tudo", null, default);

        Assert.Contains("desconhecida", chat.Calls[1][^1].Text);
        Assert.StartsWith("Não encontrei", reply.Answer);
    }

    [Fact]
    public async Task Limita_os_passos_e_valida_a_mensagem()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var loop = new ScriptedChat(true, """{"tool":"listar_cartoes","args":{}}""");

        var ex = await Assert.ThrowsAsync<AiException>(() => Agent(t, loop).ExecuteAsync(u, "cartões", null, default));
        Assert.Equal(422, ex.Status);
        Assert.Equal(5, loop.Calls.Count);
        await Assert.ThrowsAsync<AiException>(() => Agent(t, loop).ExecuteAsync(u, "  ", null, default));
    }

    [Fact]
    public async Task Ferramenta_patrimonio_devolve_so_os_dados_do_usuario()
    {
        using var t = new TestDb();
        var me = (await t.AddRegisteredUserAsync("eu@example.com", "11144477735")).Id;
        var other = (await t.AddRegisteredUserAsync("outro@example.com", "52998224725")).Id;
        await new Contabilidade.Application.Wealth.CreateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(me, new("Corrente", "checking", 1234m), default);
        await new Contabilidade.Application.Wealth.CreateAccount(t.Accounts, t.Users, t.Clock).ExecuteAsync(other, new("Do outro", "checking", 987654m), default);
        var chat = new ScriptedChat(true, """{"tool":"patrimonio","args":{}}""", """{"answer":"ok"}""");

        await Agent(t, chat).ExecuteAsync(me, "quanto tenho guardado?", null, default);

        var result = chat.Calls[1][^1].Text;
        Assert.Contains("1234", result);
        Assert.DoesNotContain("987654", result);
    }

    [Fact]
    public async Task Ferramenta_listar_objetivos_devolve_so_os_do_usuario()
    {
        using var t = new TestDb();
        var me = (await t.AddRegisteredUserAsync("eu@example.com", "11144477735")).Id;
        var other = (await t.AddRegisteredUserAsync("outro@example.com", "52998224725")).Id;
        var create = new Contabilidade.Application.Goals.CreateGoal(t.Goals, t.Users, t.Clock);
        await create.ExecuteAsync(me, new("Viagem Europa", "Viagem", 12_000m, 1_000m, 2_000m, new DateOnly(2027, 12, 15)), default);
        await create.ExecuteAsync(other, new("OBJETIVO-SECRETO", "Outro", 500m, 50m, 0m, new DateOnly(2027, 12, 15)), default);
        var chat = new ScriptedChat(true, """{"tool":"listar_objetivos","args":{}}""", """{"answer":"Faltam R$ 10.000,00."}""");

        var reply = await Agent(t, chat).ExecuteAsync(me, "quanto falta para meus objetivos?", null, default);

        Assert.Equal("Faltam R$ 10.000,00.", reply.Answer);
        var tool = chat.Calls[1][^1].Text;
        Assert.Contains("Viagem Europa", tool);
        Assert.Contains("10000", tool);
        Assert.DoesNotContain("OBJETIVO-SECRETO", tool);
    }
}
