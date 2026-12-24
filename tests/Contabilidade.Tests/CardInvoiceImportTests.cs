using Contabilidade.Application.Cards;
using Contabilidade.Application.Imports;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Tests;

/// <summary>Importação da fatura do cartão (PDF do Inter): só despesas, parcelas completas, duplicatas desmarcadas.</summary>
public class CardInvoiceImportTests
{
    // Texto no formato que o extrator devolve para a fatura (valores e nomes inventados).
    private const string Invoice = """
        Resumo da fatura
        Total da sua fatura
        R$ 560,75
        Data de Vencimento
        07/12/2026
        DESPESAS DO MÊS
        R$ 560,75
        Descritivo detalhado
        Despesas do mês R$ 560,75
        Despesas da fatura
        CARTÃO 4000****1111
        Data Movimentação Beneficiário Valor
        23 de out. 2026 LOJA ALFA (Parcela 02 de 03) - R$ 70,00
        29 de out. 2026 CAFE BETA - R$ 40,00
        06 de nov. 2026 PAGAMENTO ON LINE - + R$ 100,00
        07 de nov. 2026 LOJA GAMA (Parcela 01 de 03) - R$ 30,50
        FULANO DA SILVA
        4000****1111 07/12/2026 R$ 560,75
        Despesas da fatura
        CARTÃO 4000****1111
        10 de nov. 2026 MERCADO DELTA - R$ 120,25
        Total CARTÃO 4000****1111 R$ 260,75
        03 de nov. 2026 CURSO ONLINE (Parcela 03 de 06) - R$ 300,00
        Total CARTÃO 4000****2222 R$ 300,00
        Limite de crédito total:
        R$ 5.645,94
        DATA DOCUMENTO
        30/11/2026
        Próxima fatura
        Data de corte: 30/12/2026
        CURSO ONLINE (Parcela 04 de 06) R$ 300,00
        """;

    private sealed class FakePdf(string text) : IPdfTextExtractor { public string Extract(byte[] pdf) => text; }
    private sealed class FakeQueue : IImportQueue
    {
        public List<ImportMessage> Messages { get; } = [];
        public Task PublishAsync(ImportMessage message, CancellationToken ct) { Messages.Add(message); return Task.CompletedTask; }
    }

    private static readonly string FakePdfBase64 = Convert.ToBase64String("%PDF-1.4 teste"u8.ToArray());

    private static PreviewStatement Preview(TestDb t, string text = Invoice) =>
        new(t.Transactions, t.Categories, t.Users, new FakePdf(text), t.Clock, new PreviewCardInvoice(t.Transactions, t.Categories, t.Cards, t.Clock));

    private static async Task<Card> AddCard(TestDb t, Guid userId, string name = "Inter")
    {
        var card = Card.Create(userId, name, 5000, 30, 7, DateTime.UtcNow);
        await t.Cards.AddAsync(card, default);
        await t.Cards.SaveChangesAsync(default);
        return card;
    }

    private static List<StatementItemCommand> Commands(StatementPreviewDto p, bool invoicePaid = false) =>
        p.Items.Where(i => !i.Duplicate).Select(i => new StatementItemCommand("Expense", i.Description, i.Amount, i.Date, i.CategoryId,
            new CardPurchase(p.Invoice!.CardId!.Value, p.Invoice.InvoiceMonth, i.InstallmentNumber, i.InstallmentTotal, invoicePaid))).ToList();

    private static async Task Import(TestDb t, Guid userId, List<StatementItemCommand> items)
    {
        var queue = new FakeQueue();
        await new SubmitStatementImport(t.Categories, t.Cards, t.Users, t.ImportJobs, queue, t.Clock).ExecuteAsync(userId, items, default);
        await new ProcessStatementImport(t.Transactions, t.Categories, t.Cards, t.ImportJobs, t.Clock).ExecuteAsync(queue.Messages[0], default);
    }

    [Fact]
    public void Le_so_as_despesas_com_parcelas_cartoes_e_datas_da_fatura()
    {
        var r = InvoiceStatementParser.Parse(Invoice);

        Assert.Equal((new DateOnly(2026, 12, 7), (DateOnly?)new DateOnly(2026, 11, 30), (decimal?)560.75m), (r.DueDate, r.ClosingDate, r.ExpensesTotal));
        Assert.Equal(5, r.Lines.Count);                         // a próxima fatura (parcela 04 de 06) não entra
        Assert.Equal((1, 100m), (r.IgnoredCredits, r.IgnoredCreditsTotal)); // pagamento da fatura anterior: ignorado
        Assert.False(r.HasOtherCredits);
        Assert.Null(r.Warning);                                 // a soma bate com "Despesas do mês"

        var primeira = r.Lines[0];
        Assert.Equal(("LOJA ALFA", new DateOnly(2026, 10, 23), 70.00m, (int?)2, (int?)3, (string?)"1111"),
            (primeira.Description, primeira.PurchaseDate, primeira.Amount, primeira.InstallmentNumber, primeira.InstallmentTotal, primeira.CardEnding));
        var sushi = r.Lines[1];
        Assert.Equal(((int?)null, (int?)null), (sushi.InstallmentNumber, sushi.InstallmentTotal));
        Assert.Equal("2222", r.Lines[4].CardEnding);            // o final vem do "Total CARTÃO" que fecha o grupo
    }

    [Fact]
    public void Linha_que_nao_foi_lida_faz_a_soma_nao_bater_e_gera_aviso()
    {
        var r = InvoiceStatementParser.Parse(Invoice.Replace("29 de out. 2026 CAFE BETA - R$ 40,00\n", ""));

        Assert.Equal(4, r.Lines.Count);
        Assert.Contains("não bate", r.Warning);
    }

    [Fact]
    public void Descricao_quebrada_em_duas_linhas_e_juntada()
    {
        var text = Invoice.Replace("03 de nov. 2026 CURSO ONLINE (Parcela 03 de 06) - R$ 300,00", "03 de nov. 2026 CURSO ONLINE DE TESTE (Parcela 03\nde 06) - R$ 300,00");

        var curso = InvoiceStatementParser.Parse(text).Lines[4];

        Assert.Equal(("CURSO ONLINE DE TESTE", (int?)3, (int?)6), (curso.Description, curso.InstallmentNumber, curso.InstallmentTotal));
    }

    [Fact]
    public void Estorno_e_credito_que_nao_e_pagamento_e_sinalizado_mas_nao_importado()
    {
        var r = InvoiceStatementParser.Parse(Invoice.Replace("PAGAMENTO ON LINE", "ESTORNO COMPRA"));

        Assert.True(r.HasOtherCredits);
        Assert.Equal(5, r.Lines.Count);
    }

    [Fact]
    public void Reconhece_a_fatura_e_nao_a_confunde_com_extrato_nem_aceita_fatura_de_outro_banco()
    {
        Assert.True(InvoiceStatementParser.LooksLikeInvoice(Invoice));
        Assert.False(InvoiceStatementParser.LooksLikeInvoice("Extrato conta corrente\n10/12/2026 PAGAMENTO FATURA INTER 1.000,00"));
        Assert.True(InvoiceStatementParser.LooksLikeUnsupportedInvoice("Fatura do cartão\nVencimento 10/12\nPagamento mínimo R$ 50,00"));
        Assert.False(InvoiceStatementParser.LooksLikeUnsupportedInvoice(Invoice));
    }

    [Fact]
    public async Task Pdf_de_fatura_de_outro_banco_e_recusado_com_explicacao()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            Preview(t, "Fatura do cartão\nVencimento 10/12\nPagamento mínimo R$ 50,00").ExecuteAsync(u, null, FakePdfBase64, default));

        Assert.Contains("fatura do Inter", ex.Message);
    }

    [Fact]
    public async Task Previa_sugere_o_cartao_inter_e_o_mes_do_fechamento_e_traz_so_despesas()
    {
        using var t = new TestDb();   // hoje = 2026-12-15
        var u = (await t.AddRegisteredUserAsync()).Id;
        var inter = await AddCard(t, u);
        await AddCard(t, u, "Nubank");

        var p = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);

        Assert.NotNull(p.Invoice);
        Assert.Equal((inter.Id, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 7)), (p.Invoice.CardId, p.Invoice.InvoiceMonth, p.Invoice.DueDate));
        Assert.True(p.Invoice.SuggestPaid);                      // vencimento 07/12 já passou
        Assert.Equal((1, 100m), (p.Invoice.IgnoredCredits, p.Invoice.IgnoredCreditsTotal));
        Assert.Equal(5, p.Items.Count);
        Assert.All(p.Items, i => Assert.Equal("Expense", i.Type));
        Assert.Equal(0, p.Duplicates);
    }

    [Fact]
    public async Task Cartao_que_fecha_dia_1_e_vence_dia_7_poe_a_fatura_no_mes_do_vencimento()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        // Convenção do usuário: fecha dia 1, vence dia 7. A fatura que vence em 07/12 é a de dezembro, embora o PDF feche em 30/11.
        var card = Card.Create(u, "Inter", 5000, 1, 7, DateTime.UtcNow);
        await t.Cards.AddAsync(card, default);
        await t.Cards.SaveChangesAsync(default);

        var p = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);
        Assert.Equal(new DateOnly(2026, 12, 1), p.Invoice!.InvoiceMonth);

        await Import(t, u, [new("Expense", "Curso", 300m, new(2026, 9, 3), null, new CardPurchase(card.Id, p.Invoice.InvoiceMonth, 3, 6, InvoicePaid: false))]);
        var all = (await t.Transactions.ListCardInvoiceAsync(u, card.Id, new(2026, 1, 1), new(2027, 12, 31), default)).OrderBy(x => x.InstallmentNumber).ToList();
        // parcela 3 de 6 na fatura de dezembro: a 1ª é a de outubro e a 6ª a de março
        Assert.Equal([new(2026, 10, 1), new(2026, 11, 1), new(2026, 12, 1), new(2027, 1, 1), new(2027, 2, 1), new(2027, 3, 1)], all.Select(x => x.PaymentDate));
        var dezembro = await new GetCardInvoice(t.Cards, t.Transactions, t.Categories, t.Users, t.Clock).ExecuteAsync(u, card.Id, 2026, 12, default);
        Assert.Equal(300m, dezembro!.Invoice!.Total);
    }

    [Fact]
    public async Task Sem_cartao_obvio_o_usuario_escolhe_e_cartao_de_outro_usuario_e_recusado()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var other = (await t.AddRegisteredUserAsync("outro@x.com", "111.444.777-35")).Id;
        var a = await AddCard(t, u, "Visa");
        await AddCard(t, u, "Master");
        var foreign = await AddCard(t, other);

        var open = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);
        var chosen = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default, a.Id);

        Assert.Null(open.Invoice!.CardId);
        Assert.Equal(a.Id, chosen.Invoice!.CardId);
        await Assert.ThrowsAsync<DomainException>(() => Preview(t).ExecuteAsync(u, null, FakePdfBase64, default, foreign.Id));
    }

    [Fact]
    public async Task Despesas_ja_lancadas_vem_marcadas_como_duplicata()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var card = await AddCard(t, u);
        var now = DateTime.UtcNow;
        await t.Transactions.AddRangeAsync([
            // parcela 2 de 3 da Loja Alfa já está no cartão, na fatura de novembro (valor com 1 centavo de arredondamento)
            Transaction.Create(u, TransactionType.Expense, "Loja Alfa", 69.99m, new(2026, 11, 23), new(2026, 11, 30), TransactionStatus.Pending, card.Id, new Installment(Guid.NewGuid(), 2, 3), null, now),
            // o Mercado Delta foi lançado à mão, sem cartão, no mesmo dia e valor
            Transaction.Create(u, TransactionType.Expense, "Mercado Delta", 120.25m, new(2026, 11, 10), null, TransactionStatus.Paid, null, null, null, now),
            // mesmo nome e valor, mas outra compra (outro dia): não é duplicata do Cafe Beta
            Transaction.Create(u, TransactionType.Expense, "Cafe Beta", 40.00m, new(2026, 9, 1), new(2026, 9, 30), TransactionStatus.Paid, card.Id, null, null, now),
        ], default);
        await t.Transactions.SaveChangesAsync(default);

        var p = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);

        Assert.Equal(["LOJA ALFA", "MERCADO DELTA"], p.Items.Where(i => i.Duplicate).Select(i => i.Description).Order().ToList());
        Assert.Equal(2, p.Duplicates);
        Assert.False(p.Items.Single(i => i.Description == "CAFE BETA").Duplicate);
    }

    [Fact]
    public async Task Parcela_3_de_6_cria_as_6_parcelas_a_partir_do_mes_da_primeira_no_cartao_escolhido()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var card = await AddCard(t, u);
        // Curso comprado em 03/09: a fatura de novembro traz a parcela 3 de 6 (a 1ª foi em setembro, a 6ª será em fevereiro).
        var item = new StatementItemCommand("Expense", "Curso", 300m, new(2026, 9, 3), null, new CardPurchase(card.Id, new(2026, 11, 1), 3, 6, InvoicePaid: false));

        await Import(t, u, [item]);

        var all = (await t.Transactions.ListCardInvoiceAsync(u, card.Id, new(2026, 9, 1), new(2027, 2, 28), default)).OrderBy(x => x.InstallmentNumber).ToList();
        Assert.Equal(6, all.Count);
        Assert.Single(all.Select(x => x.InstallmentGroupId).Distinct());
        Assert.All(all, x => Assert.Equal((card.Id, 300m, 6), (x.CardId, x.Amount, x.InstallmentTotal)));
        Assert.Equal([1, 2, 3, 4, 5, 6], all.Select(x => x.InstallmentNumber!.Value));
        Assert.Equal([new(2026, 9, 3), new(2026, 10, 3), new(2026, 11, 3), new(2026, 12, 3), new(2027, 1, 3), new(2027, 2, 3)], all.Select(x => x.Date));
        Assert.Equal([new(2026, 9, 30), new(2026, 10, 30), new(2026, 11, 30), new(2026, 12, 30), new(2027, 1, 30), new(2027, 2, 28)], all.Select(x => x.PaymentDate));
        // faturas anteriores já foram cobradas; a desta fatura segue o que o usuário disse (aqui: ainda não paga); as futuras ficam pendentes
        Assert.Equal([TransactionStatus.Paid, TransactionStatus.Paid, TransactionStatus.Pending, TransactionStatus.Pending, TransactionStatus.Pending, TransactionStatus.Pending],
            all.Select(x => x.Status));
    }

    [Fact]
    public async Task Fatura_marcada_como_paga_baixa_as_compras_dela_mas_nao_as_parcelas_futuras()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var card = await AddCard(t, u);

        await Import(t, u, [
            new("Expense", "Curso", 300m, new(2026, 9, 3), null, new CardPurchase(card.Id, new(2026, 11, 1), 3, 6, InvoicePaid: true)),
            new("Expense", "Mercado", 50m, new(2026, 11, 8), null, new CardPurchase(card.Id, new(2026, 11, 1), null, null, InvoicePaid: true)),
        ]);

        var invoice = await new GetCardInvoice(t.Cards, t.Transactions, t.Categories, t.Users, t.Clock).ExecuteAsync(u, card.Id, 2026, 11, default);
        Assert.Equal(("Paid", 350m, 2), (invoice!.Invoice!.Status, invoice.Invoice.Total, invoice.Invoice.Items.Count));
        var dec = await new GetCardInvoice(t.Cards, t.Transactions, t.Categories, t.Users, t.Clock).ExecuteAsync(u, card.Id, 2026, 12, default);
        Assert.Equal(TransactionStatus.Pending.ToString(), dec!.Invoice!.Items.Single().Status);
    }

    [Fact]
    public async Task Importar_a_mesma_fatura_de_novo_marca_tudo_como_duplicata()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        await AddCard(t, u);
        var first = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);
        await Import(t, u, Commands(first));

        var again = await Preview(t).ExecuteAsync(u, null, FakePdfBase64, default);

        Assert.Equal(5, again.Duplicates);
        Assert.All(again.Items, i => Assert.True(i.Duplicate));
    }

    [Fact]
    public async Task Recusa_cartao_de_outro_usuario_entrada_no_cartao_e_parcela_invalida()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var other = (await t.AddRegisteredUserAsync("outro@x.com", "111.444.777-35")).Id;
        var mine = await AddCard(t, u);
        var foreign = await AddCard(t, other);
        var month = new DateOnly(2026, 11, 1);

        await Assert.ThrowsAsync<DomainException>(() => Import(t, u, [new("Expense", "X", 10m, new(2026, 11, 1), null, new CardPurchase(foreign.Id, month, null, null, false))]));
        await Assert.ThrowsAsync<DomainException>(() => Import(t, u, [new("Income", "X", 10m, new(2026, 11, 1), null, new CardPurchase(mine.Id, month, null, null, false))]));
        await Assert.ThrowsAsync<DomainException>(() => Import(t, u, [new("Expense", "X", 10m, new(2026, 11, 1), null, new CardPurchase(mine.Id, month, 7, 6, false))]));
        await Assert.ThrowsAsync<DomainException>(() => Import(t, u, [new("Expense", "X", 10m, new(2026, 11, 1), null, new CardPurchase(mine.Id, month, 2, null, false))]));
        Assert.Empty(await t.Transactions.ListCardInvoiceAsync(u, mine.Id, new(2020, 1, 1), new(2030, 1, 1), default));
    }

    [Fact]
    public void Mensagem_da_fila_com_cartao_e_parcela_sobrevive_a_serializacao()
    {
        var card = Guid.NewGuid();
        var message = new ImportMessage(Guid.NewGuid(), Guid.NewGuid(),
            [new("Expense", "Curso", 300m, new(2026, 9, 3), null, new CardPurchase(card, new(2026, 11, 1), 3, 6, true)), new("Income", "Salário", 10m, new(2026, 9, 3), null)]);

        var back = System.Text.Json.JsonSerializer.Deserialize<ImportMessage>(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(message, System.Text.Json.JsonSerializerOptions.Web), System.Text.Json.JsonSerializerOptions.Web)!;

        Assert.Equal(new CardPurchase(card, new(2026, 11, 1), 3, 6, true), back.Items[0].Card);
        Assert.Null(back.Items[1].Card);   // mensagem antiga (sem cartão) continua valendo
    }
}
