using Contabilidade.Application.Legacy;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class RecurrenceTests
{
    // Relógio fixo: 2026-12-15.
    private static CreateTransaction Create(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);
    private static RecurrenceWindow Window(TestDb t) => new(t.Transactions, t.Clock);
    private static ListMonthTransactions List(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, Window(t), t.Clock);
    private static UpdateTransaction Update(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock);

    private static Task<IReadOnlyList<TransactionDto>> Monthly(TestDb t, Guid user, string desc, decimal amount, string date, DateOnly? end = null, string type = "expense") =>
        Create(t).ExecuteAsync(user, new(type, desc, amount, DateOnly.Parse(date), null, null, null, null, null, null, "monthly", end), default);

    [Fact]
    public async Task Cria_o_mestre_e_as_tres_proximas_ocorrencias_pendentes()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");

        Assert.Equal(4, created.Count);
        Assert.All(created, c => Assert.True(c.IsRecurring));
        Assert.Single(created.Select(c => c.RecurrenceId).Distinct());
        Assert.Equal(created[0].Id, created[0].RecurrenceId); // o mestre dá nome à série
        Assert.All(created, c => Assert.Equal("Pending", c.Status));
        Assert.Equal(new DateOnly(2027, 3, 5), created.Max(c => c.Date));
    }

    [Fact]
    public async Task Respeita_a_data_limite_e_o_ultimo_dia_do_mes()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var limited = await Monthly(t, u, "Curso", 200m, "2026-12-05", end: new DateOnly(2027, 1, 31));
        Assert.Equal(2, limited.Count);

        var day31 = await Monthly(t, u, "Seguro", 90m, "2026-12-31");
        Assert.Contains(day31, c => c.Date == new DateOnly(2027, 2, 28));
    }

    [Fact]
    public async Task Janela_repoe_meses_que_faltam_so_a_frente_de_hoje()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Monthly(t, u, "Aluguel", 1500m, "2026-09-05"); // set/out/nov/dez; hoje é 15/12 -> faltam jan, fev, mar

        var jan = await List(t).ExecuteAsync(u, 2027, 1, default);
        Assert.Single(jan.Items, i => i.Description == "Aluguel");
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 3, default)).Items);
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 5, default)).Items); // gerado ao abrir o mês
        Assert.Empty((await List(t).ExecuteAsync(u, 2031, 1, default)).Items);  // além do teto de 36 meses
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 1, default)).Items, i => i.Description == "Aluguel"); // sem duplicar
    }

    [Fact]
    public async Task Pular_esconde_a_ocorrencia_e_a_serie_nao_a_recria()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");
        var dec = created.Single(c => c.Date.Month == 12);

        await new SkipTransaction(t.Transactions, t.Categories, t.Cards, t.Users).ExecuteAsync(u, dec.Id, default);

        Assert.Empty((await List(t).ExecuteAsync(u, 2026, 12, default)).Items);
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 1, default)).Items);
    }

    [Fact]
    public async Task Excluir_uma_ocorrencia_recorrente_a_cancela_em_vez_de_apagar()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");
        var dec = created.Single(c => c.Date.Month == 12);

        await new DeleteTransaction(t.Transactions, t.Categories, t.Cards, t.Users).ExecuteAsync(u, dec.Id, default);

        Assert.Empty((await List(t).ExecuteAsync(u, 2026, 12, default)).Items); // não volta pela janela
    }

    [Fact]
    public async Task Pular_exige_ocorrencia_pendente_de_serie()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var single = (await Create(t).ExecuteAsync(u, new("expense", "Avulso", 10m, new DateOnly(2026, 12, 10), null, null, null, null, null, null), default)).Single();

        await Assert.ThrowsAsync<DomainException>(() =>
            new SkipTransaction(t.Transactions, t.Categories, t.Cards, t.Users).ExecuteAsync(u, single.Id, default));
    }

    [Fact]
    public async Task Editar_esta_e_as_proximas_muda_so_as_pendentes_posteriores()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");
        var jan = created.Single(c => c.Date.Month == 1);

        await Update(t).ExecuteAsync(u, jan.Id,
            new("expense", "Aluguel novo", 1700m, jan.Date, "pending", null, null, "allfuture"), default);

        var dec = (await List(t).ExecuteAsync(u, 2026, 12, default)).Items.Single();
        Assert.Equal(1500m, dec.Amount);                              // anterior não muda
        Assert.Equal(1700m, (await List(t).ExecuteAsync(u, 2027, 1, default)).Items.Single().Amount);
        Assert.Equal("Aluguel novo", (await List(t).ExecuteAsync(u, 2027, 3, default)).Items.Single().Description);

        // E os meses criados depois seguem o dado mais novo.
        Assert.Equal(1700m, (await List(t).ExecuteAsync(u, 2027, 3, default)).Items.Single().Amount);
    }

    [Fact]
    public async Task Editar_so_esta_nao_mexe_nas_outras_e_modo_invalido_em_avulso_falha()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");
        var jan = created.Single(c => c.Date.Month == 1);

        await Update(t).ExecuteAsync(u, jan.Id, new("expense", "Aluguel", 1600m, jan.Date, "pending", null, null), default);
        Assert.Equal(1500m, (await List(t).ExecuteAsync(u, 2027, 2, default)).Items.Single().Amount);

        var single = (await Create(t).ExecuteAsync(u, new("expense", "Avulso", 10m, new DateOnly(2026, 12, 10), null, null, null, null, null, null), default)).Single();
        await Assert.ThrowsAsync<DomainException>(() =>
            Update(t).ExecuteAsync(u, single.Id, new("expense", "Avulso", 10m, single.Date, "pending", null, null, "allfuture"), default));
    }

    [Fact]
    public async Task Pular_nao_reaparece_nos_totais_e_recorrencia_no_cartao_ou_parcelada_e_recusada()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var created = await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");
        await new SkipTransaction(t.Transactions, t.Categories, t.Cards, t.Users).ExecuteAsync(u, created.Single(c => c.Date.Month == 12).Id, default);

        Assert.Equal(0m, (await List(t).ExecuteAsync(u, 2026, 12, default)).Totals.Expense);

        await Assert.ThrowsAsync<DomainException>(() =>
            Create(t).ExecuteAsync(u, new("expense", "Parcelado", 300m, new DateOnly(2026, 12, 5), null, null, null, null, 3, null, "monthly", null), default));
    }

    [Fact]
    public async Task Importacao_legada_traz_planejados_mensais_em_aberto_uma_unica_vez()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        // Série A: raiz pendente + 1 filha. Série B: raiz liquidada (já é lançamento) + 1 filha pendente. C: semanal (fora do escopo).
        var json = $$"""
        {"user":{"id":1,"email":"{{u.Email.Value}}","nome":"x"},"cards":[],"transactions":[],
         "planned":[
          {"id":"00000000-0000-0000-0000-00000000000a","descricao":"Aluguel","tipo":"DESPESA","valor":1500,"data_prevista":"2026-12-05","idcategoria":null,"recorrencia":"MENSAL","data_limite_recorrencia":"2027-06-05","status":"PENDING","parent_recurrence_id":null},
          {"id":"00000000-0000-0000-0000-0000000000a1","descricao":"Aluguel","tipo":"DESPESA","valor":1500,"data_prevista":"2027-01-05","idcategoria":null,"recorrencia":"MENSAL","data_limite_recorrencia":"2027-06-05","status":"PENDING","parent_recurrence_id":"00000000-0000-0000-0000-00000000000a"},
          {"id":"00000000-0000-0000-0000-00000000000b","descricao":"Salário","tipo":"RECEITA","valor":5000,"data_prevista":"2026-11-30","idcategoria":null,"recorrencia":"MENSAL","data_limite_recorrencia":null,"status":"SETTLED","parent_recurrence_id":null},
          {"id":"00000000-0000-0000-0000-0000000000b1","descricao":"Salário","tipo":"RECEITA","valor":5000,"data_prevista":"2026-12-30","idcategoria":null,"recorrencia":"MENSAL","data_limite_recorrencia":null,"status":"PENDING","parent_recurrence_id":"00000000-0000-0000-0000-00000000000b"},
          {"id":"00000000-0000-0000-0000-00000000000c","descricao":"Semanal","tipo":"DESPESA","valor":10,"data_prevista":"2026-12-20","idcategoria":null,"recorrencia":"SEMANAL","data_limite_recorrencia":null,"status":"PENDING","parent_recurrence_id":null}
         ]}
        """;
        var importer = new ImportLegacyData(t.Users, t.Cards, t.Transactions, t.Categories, t.Budgets, t.Goals, t.Loans, t.Clock);
        var data = System.Text.Json.JsonSerializer.Deserialize<LegacyExport>(json)!;

        Assert.Equal(3, (await importer.ExecuteAsync(data, null, default)).PlannedImported);
        Assert.Equal(0, (await importer.ExecuteAsync(data, null, default)).PlannedImported);

        var dec = (await List(t).ExecuteAsync(u.Id, 2026, 12, default)).Items;
        Assert.Contains(dec, i => i.Description == "Aluguel" && i.IsRecurring);
        Assert.Contains(dec, i => i.Description == "Salário" && i.Type == "Income");
        Assert.DoesNotContain(dec, i => i.Description == "Semanal");
        // A janela segue a partir da série importada: fevereiro do aluguel nasce, mas só até a data limite.
        Assert.Single((await List(t).ExecuteAsync(u.Id, 2027, 2, default)).Items, i => i.Description == "Aluguel");
        Assert.Single((await List(t).ExecuteAsync(u.Id, 2027, 3, default)).Items, i => i.Description == "Salário");
    }

    [Fact]
    public async Task Serie_sem_fim_gera_o_mes_futuro_aberto_sem_duplicar_e_respeita_pulos()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await Monthly(t, u, "Aluguel", 1500m, "2026-12-05");

        foreach (var (y, m) in new[] { (2027, 6), (2027, 12) })
        {
            var month = await List(t).ExecuteAsync(u, y, m, default);
            var item = Assert.Single(month.Items, i => i.Description == "Aluguel");
            Assert.Equal("Pending", item.Status);
        }
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 6, default)).Items); // idempotente
        Assert.Single((await List(t).ExecuteAsync(u, 2027, 9, default)).Items); // meses do meio também foram preenchidos

        var sep = (await List(t).ExecuteAsync(u, 2027, 9, default)).Items.Single();
        await new SkipTransaction(t.Transactions, t.Categories, t.Cards, t.Users).ExecuteAsync(u, sep.Id, default);
        Assert.Empty((await List(t).ExecuteAsync(u, 2027, 9, default)).Items);
    }

    [Fact]
    public async Task Repetir_ate_cria_todas_as_ocorrencias_ate_a_data()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var created = await Monthly(t, u, "Seguro", 90m, "2026-12-31", end: new DateOnly(2027, 12, 31));

        Assert.Equal(13, created.Count); // dez/26 a dez/27
        Assert.Equal(new DateOnly(2027, 12, 31), created.Max(c => c.Date));
        Assert.Contains(created, c => c.Date == new DateOnly(2027, 2, 28)); // dia 31 ajustado
    }
}
