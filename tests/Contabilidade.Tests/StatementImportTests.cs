using Contabilidade.Application.Ai;
using Contabilidade.Application.Imports;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Infrastructure.Imports;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Core;

namespace Contabilidade.Tests;

public class StatementImportTests
{
    [Fact]
    public void Le_csv_com_ponto_e_virgula_valor_com_sinal_e_virgula_decimal()
    {
        var csv = "Data;Descrição;Valor;Saldo\n10/12/2026;PIX RECEBIDO JOAO;1.500,50;5.000,00\n11/12/2026;MERCADO BOM PRECO;-230,90;4.769,10\n";

        var r = BankStatementParser.Parse(csv);

        Assert.Equal(2, r.Rows.Count);
        Assert.True(r.Rows[0].IsIncome);
        Assert.Equal(1500.50m, r.Rows[0].Amount);
        Assert.False(r.Rows[1].IsIncome);
        Assert.Equal(230.90m, r.Rows[1].Amount);
        Assert.Equal(new DateOnly(2026, 12, 11), r.Rows[1].Date);
    }

    [Fact]
    public void Le_csv_com_colunas_de_debito_e_credito_e_cabecalho_depois_de_linhas_de_titulo()
    {
        var csv = "Extrato conta corrente\nPeríodo: dezembro\n\nData,Histórico,Débito,Crédito\n2026-12-01,\"Compra, farmácia\",85.40,\n2026-12-02,Salário,,4200.00\n2026-12-03,SALDO DO DIA,,1.00\n";

        var r = BankStatementParser.Parse(csv);

        Assert.Equal(2, r.Rows.Count);
        Assert.Equal("Compra, farmácia", r.Rows[0].Description);
        Assert.False(r.Rows[0].IsIncome);
        Assert.True(r.Rows[1].IsIncome);
        Assert.Equal(1, r.SkippedLines); // linha de saldo
    }

    [Theory]
    [InlineData("R$ 1.234,56", 1234.56)]
    [InlineData("-1234.56", -1234.56)]
    [InlineData("(150,00)", -150)]
    [InlineData("150,00-", -150)]
    [InlineData("1,234.56", 1234.56)]
    public void Interpreta_valores_em_varios_formatos(string raw, double expected)
    {
        Assert.True(BankStatementParser.TryAmount(raw, out var v));
        Assert.Equal((decimal)expected, v);
    }

    [Fact]
    public void Arquivo_sem_colunas_reconheciveis_ou_vazio_e_recusado()
    {
        Assert.Throws<DomainException>(() => BankStatementParser.Parse("a;b;c\n1;2;3"));
        Assert.Throws<DomainException>(() => BankStatementParser.Parse("  "));
    }

    [Fact]
    public async Task Previa_sugere_categoria_marca_duplicata_e_nao_grava()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var csv = "Data;Descrição;Valor\n10/12/2026;MERCADO BOM PRECO;-230,90\n11/12/2026;UBER *TRIP;-32,90\n12/12/2026;PIX JOAO;500,00\n";
        var before = (await t.Transactions.ListRangeAsync(u, new(2026, 1, 1), new(2026, 12, 31), default)).Count;
        await new Contabilidade.Application.Transactions.CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(u, new("expense", "Mercado", 32.90m, new(2026, 12, 11), "paid", null, null, null, null, null), default);

        var preview = await new PreviewStatement(t.Transactions, t.Categories, t.Users, new NoPdf(), t.Clock).ExecuteAsync(u, csv, null, default);

        Assert.Equal(3, preview.Items.Count);
        Assert.Equal("Alimentação", preview.Items[0].CategoryName);
        Assert.Equal("Transporte", preview.Items[1].CategoryName);
        Assert.True(preview.Items[1].Duplicate); // mesmo valor, dia e tipo já lançados
        Assert.Equal(1, preview.Duplicates);
        Assert.Null(preview.Items[2].CategoryId); // entrada sem histórico
        Assert.Equal(before + 1, (await t.Transactions.ListRangeAsync(u, new(2026, 1, 1), new(2026, 12, 31), default)).Count);
    }

    [Fact]
    public async Task Aprende_a_categoria_pelo_historico_do_usuario()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var health = (await t.Categories.ListVisibleAsync(u, default)).First(c => c.Name == "Saúde").Id;
        await new Contabilidade.Application.Transactions.CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(u, new("expense", "Studio Pilates Centro", 200m, new(2026, 11, 5), "paid", health, null, null, null, null), default);

        var preview = await new PreviewStatement(t.Transactions, t.Categories, t.Users, new NoPdf(), t.Clock)
            .ExecuteAsync(u, "Data;Descrição;Valor\n05/12/2026;STUDIO PILATES CENTRO 12/12;-200,00\n", null, default);

        Assert.Equal(health, preview.Items[0].CategoryId);
    }

    /// <summary>Fila de mentira: guarda as mensagens (como o RabbitMQ faria) para o teste entregar ao consumidor quando quiser.</summary>
    private sealed class FakeQueue : IImportQueue
    {
        public List<ImportMessage> Messages { get; } = [];
        public bool Down { get; set; }
        public Task PublishAsync(ImportMessage message, CancellationToken ct)
        {
            if (Down) throw new QueueUnavailableException("fora do ar");
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private static SubmitStatementImport Submit(TestDb t, FakeQueue q) => new(t.Categories, t.Cards, t.Users, t.ImportJobs, q, t.Clock);
    private static ProcessStatementImport Process(TestDb t) => new(t.Transactions, t.Categories, t.Cards, t.ImportJobs, t.Clock);

    [Fact]
    public async Task Confirmar_enfileira_e_so_o_consumidor_grava_como_pago()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var food = (await t.Categories.ListVisibleAsync(a, default)).First(c => c.Name == "Alimentação").Id;
        var queue = new FakeQueue();

        var job = await Submit(t, queue).ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), food), new("income", "Salário", 5000m, new(2026, 12, 5), null)], default);

        Assert.Equal("Queued", job.Status);
        Assert.Equal(2, job.Total);
        Assert.Single(queue.Messages);
        Assert.Empty(await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default)); // ainda nada gravado

        await Process(t).ExecuteAsync(queue.Messages[0], default);

        var saved = await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default);
        Assert.Equal(2, saved.Count);
        Assert.All(saved, x => Assert.Equal(TransactionStatus.Paid, x.Status));
        var done = await new GetImportJob(t.ImportJobs).ExecuteAsync(a, job.Id, default);
        Assert.Equal("Completed", done.Status);
        Assert.Equal(2, done.Processed);
    }

    [Fact]
    public async Task Mensagem_entregue_duas_vezes_nao_duplica_lancamentos()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync()).Id;
        var queue = new FakeQueue();
        await Submit(t, queue).ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), null)], default);

        await Process(t).ExecuteAsync(queue.Messages[0], default);
        await Process(t).ExecuteAsync(queue.Messages[0], default); // reentrega do broker

        Assert.Single(await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default));
    }

    [Fact]
    public async Task Dados_invalidos_sao_recusados_antes_de_enfileirar()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync()).Id;
        var food = (await t.Categories.ListVisibleAsync(a, default)).First(c => c.Name == "Alimentação").Id;
        var queue = new FakeQueue();

        // categoria de despesa em uma entrada, lista vazia e categoria inexistente
        await Assert.ThrowsAsync<DomainException>(() => Submit(t, queue).ExecuteAsync(a, [new("income", "X", 10m, new(2026, 12, 6), food)], default));
        await Assert.ThrowsAsync<DomainException>(() => Submit(t, queue).ExecuteAsync(a, [], default));
        await Assert.ThrowsAsync<DomainException>(() => Submit(t, queue).ExecuteAsync(a, [new("expense", "X", 10m, new(2026, 12, 6), Guid.NewGuid())], default));
        Assert.Empty(queue.Messages);
    }

    [Fact]
    public async Task Fila_fora_do_ar_marca_o_recibo_como_falho_e_nao_grava_nada()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync()).Id;
        var queue = new FakeQueue { Down = true };

        var ex = await Assert.ThrowsAsync<QueueUnavailableException>(() => Submit(t, queue).ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), null)], default));

        Assert.Contains("tente novamente", ex.Message);
        Assert.Empty(await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default));
    }

    [Fact]
    public async Task Falha_definitiva_aparece_no_recibo_e_a_mensagem_nao_grava_mais()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync()).Id;
        var queue = new FakeQueue();
        var job = await Submit(t, queue).ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), null)], default);

        await Process(t).FailAsync(job.Id, "falhou várias vezes", default);
        await Process(t).ExecuteAsync(queue.Messages[0], default);

        var after = await new GetImportJob(t.ImportJobs).ExecuteAsync(a, job.Id, default);
        Assert.Equal("Failed", after.Status);
        Assert.Equal("falhou várias vezes", after.Error);
        Assert.Empty(await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default));
    }

    [Fact]
    public async Task Gravacao_e_tudo_ou_nada_e_o_recibo_e_isolado_por_usuario()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var b = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;
        var queue = new FakeQueue();
        var job = await Submit(t, queue).ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), null)], default);

        // mensagem adulterada: segundo item com categoria inexistente => nenhum item entra
        var bad = queue.Messages[0] with { Items = [queue.Messages[0].Items[0], new("expense", "Outro", 5m, new(2026, 12, 4), Guid.NewGuid())] };
        await Assert.ThrowsAsync<DomainException>(() => Process(t).ExecuteAsync(bad, default));
        Assert.Empty(await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default));

        // mensagem em nome de outro usuário é ignorada; o outro usuário não enxerga o recibo
        await Process(t).ExecuteAsync(queue.Messages[0] with { UserId = b }, default);
        Assert.Empty(await t.Transactions.ListRangeAsync(b, new(2026, 12, 1), new(2026, 12, 31), default));
        await Assert.ThrowsAsync<NotFoundException>(() => new GetImportJob(t.ImportJobs).ExecuteAsync(b, job.Id, default));
    }

    private sealed class NoPdf : IPdfTextExtractor { public string Extract(byte[] pdf) => throw new InvalidOperationException(); }

    [Fact]
    public void Pdf_com_sinal_e_saldo_usa_o_primeiro_valor_e_o_ano_do_documento()
    {
        var text = "Extrato dezembro de 2026\nData Histórico Valor Saldo\n10/12 COMPRA MERCADO BOM PRECO -230,90 4.769,10\n12/12 PIX RECEBIDO JOAO 1.500,00 6.269,10\n13/12 SALDO DO DIA 6.269,10\n";

        var r = BankStatementParser.ParsePdfText(text, 2020);

        Assert.Equal(2, r.Rows.Count);
        Assert.Equal(new DateOnly(2026, 12, 10), r.Rows[0].Date);
        Assert.Equal("COMPRA MERCADO BOM PRECO", r.Rows[0].Description);
        Assert.Equal(230.90m, r.Rows[0].Amount);
        Assert.False(r.Rows[0].IsIncome);
        Assert.True(r.Rows[1].IsIncome);
        Assert.Null(r.Warning); // o PDF marca saídas com "-": valor sem sinal é entrada, sem precisar deduzir
    }

    [Fact]
    public void Pdf_com_letra_C_D_e_sem_indicacao_deduz_pela_descricao_e_avisa()
    {
        var text = "01/12/2026 SUPERMERCADO X 85,40 D\n02/12/2026 SALÁRIO EMPRESA 4.200,00 C\n03/12/2026 PIX RECEBIDO MARIA 100,00\n04/12/2026 UBER TRIP 20,00\n";

        var r = BankStatementParser.ParsePdfText(text, 2026);

        Assert.False(r.Rows[0].IsIncome);
        Assert.True(r.Rows[1].IsIncome);
        Assert.True(r.Rows[2].IsIncome); // deduzido
        Assert.False(r.Rows[3].IsIncome); // deduzido
        Assert.NotNull(r.Warning);
    }

    [Fact]
    public void Pdf_sem_texto_ou_sem_lancamentos_e_recusado_com_orientacao()
    {
        Assert.Throws<DomainException>(() => BankStatementParser.ParsePdfText("   ", 2026));
        Assert.Throws<DomainException>(() => BankStatementParser.ParsePdfText("Apenas um título\nsem lançamentos", 2026));
    }

    [Fact]
    public async Task Le_um_pdf_de_verdade_de_ponta_a_ponta_e_recusa_arquivo_que_nao_e_pdf()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(595, 842);
        page.AddText("Extrato 2026", 12, new PdfPoint(40, 780), font);
        page.AddText("10/12/2026 MERCADO BOM PRECO -230,90", 12, new PdfPoint(40, 750), font);
        page.AddText("11/12/2026 UBER TRIP -32,90", 12, new PdfPoint(40, 730), font);
        var pdfBase64 = Convert.ToBase64String(builder.Build());
        var useCase = new PreviewStatement(t.Transactions, t.Categories, t.Users, new PdfTextExtractor(), t.Clock);

        var r = await useCase.ExecuteAsync(u, null, pdfBase64, default);

        Assert.Equal(2, r.Items.Count);
        Assert.Equal("Alimentação", r.Items[0].CategoryName);
        Assert.Equal("Expense", r.Items[1].Type);
        await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(u, null, Convert.ToBase64String("não sou pdf"u8.ToArray()), default));
    }

    [Fact]
    public async Task Pdf_com_bytes_zerados_antes_do_cabecalho_tambem_e_lido()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(595, 842);
        page.AddText("Extrato 2026", 12, new PdfPoint(40, 780), font);
        page.AddText("10/12/2026 MERCADO BOM PRECO -230,90", 12, new PdfPoint(40, 750), font);
        // O app do banco entregou o arquivo com ~500 KB de zeros no começo.
        var pdf = new byte[500_000].Concat(builder.Build()).ToArray();

        var r = await new PreviewStatement(t.Transactions, t.Categories, t.Users, new PdfTextExtractor(), t.Clock)
            .ExecuteAsync(u, null, Convert.ToBase64String(pdf), default);

        Assert.Single(r.Items);
        Assert.Equal(230.90m, r.Items[0].Amount);
    }

    private const string InterCsv = "Extrato Conta Corrente \nConta ;123456\nPeríodo ;17/11/2026 a 17/12/2026\nSaldo ;59,47\n\n" +
        "Data Lançamento;Histórico;Descrição;Valor;Saldo\n" +
        "16/12/2026;Pix enviado ;Maria Souza Lima;-200,00;59,47\n" +
        "11/12/2026;Pix enviado ;Telha Combustiveis E Lubrificantes Ltda;-20,02;366,97\n" +
        "06/12/2026;Pix recebido ;Francisco Das Chagas Duarte Rodrigues;2.200,00;5.000,00\n" +
        "04/12/2026;Pagamento efetuado;Pagamento Fatura - FRANCISCO DAS CHAGAS DUART;-2.025,38;2.900,00\n" +
        "24/11/2026;Aplicação;Cdb Porq Obj Banco Inter S A;-4,00;10,00\n" +
        "10/12/2026;Pagamento de Título;BANCO BRADESCO S A.- EMPF;-94,95;386,99\n";

    [Fact]
    public async Task Extrato_do_Inter_combina_historico_e_descricao_e_classifica_as_linhas()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id; // nome cadastrado: "Chagas Duarte"

        var r = await new PreviewStatement(t.Transactions, t.Categories, t.Users, new NoPdf(), t.Clock).ExecuteAsync(u, InterCsv, null, default);

        Assert.Equal(6, r.Items.Count);
        var person = r.Items[0];
        Assert.StartsWith("Pix enviado - Maria Souza", person.Description);
        Assert.Equal(StatementKind.PersonPix, person.Kind);
        Assert.Null(person.CategoryId);   // PIX para pessoa: sem categoria
        Assert.False(person.NeedsAi);     // e a IA não é chamada para ele
        Assert.Null(r.Items[1].Kind);     // PIX para empresa segue o fluxo normal
        Assert.Equal("Transporte", r.Items[1].CategoryName);
        Assert.Equal(StatementKind.OwnTransfer, r.Items[2].Kind);
        Assert.Equal(StatementKind.CardInvoice, r.Items[3].Kind);
        Assert.Equal(StatementKind.Investment, r.Items[4].Kind);
        Assert.Null(r.Items[5].Kind);
        Assert.True(r.Items[5].NeedsAi);  // sem histórico nem palavra-chave: vai para a IA
    }

    [Fact]
    public void Extrato_do_Itau_em_pdf_junta_descricao_quebrada_e_ignora_saldo_do_dia()
    {
        var text = "FULANO DE TAL\nExtrato conta corrente\nPeríodo de visualização: 01/01/2026 até 17/12/2026\n" +
            "Data Lançamentos Descrição Valor (R$) Saldo (R$)\n" +
            "17/12/2026 COMPRA DÉBITO MATEUS SUPRMERCADOS -55,27\n" +
            "17/12/2026 PIX RECEBIDO THAISSA AGUIAR BOTO\nVASCONCELOS\n136,88\n" +
            "16/12/2026 266,40\n" +
            "16/12/2026 PAGAMENTO DE PIX QR\nCODE\nJOSE SERGIO DIAS\nCARNEIRO FILHO\n-15,30\n" +
            "10/12/2026 281,70\n" +
            "Data Lançamentos Descrição Valor (R$) Saldo (R$)\n" +
            "09/12/2026 RESGATE INT RESGATE TEAMUSD10A 300,00\n" +
            "08/12/2026 PIX RECEBIDO 56.200.841 FABIO AZEVEDO\nADRIANO FILHO\n45,00\n";

        var r = BankStatementParser.ParsePdfText(text, 2020);

        Assert.Equal(5, r.Rows.Count);
        Assert.Equal(new DateOnly(2026, 12, 17), r.Rows[0].Date);
        Assert.Equal("PIX RECEBIDO THAISSA AGUIAR BOTO VASCONCELOS", r.Rows[1].Description);
        Assert.True(r.Rows[1].IsIncome);
        Assert.Equal("PAGAMENTO DE PIX QR CODE JOSE SERGIO DIAS CARNEIRO FILHO", r.Rows[2].Description);
        Assert.Equal(15.30m, r.Rows[2].Amount);
        Assert.False(r.Rows[2].IsIncome);
        Assert.True(r.Rows[3].IsIncome);
        Assert.Equal("PIX RECEBIDO 56.200.841 FABIO AZEVEDO ADRIANO FILHO", r.Rows[4].Description);
        Assert.Null(r.Warning);
    }

    private sealed class FakeChat(bool local, string reply) : IAiChat
    {
        public bool KeepsDataLocal => local;
        public int Calls { get; private set; }
        public Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct) { Calls++; return Task.FromResult(reply); }
    }

    [Fact]
    public async Task Ia_categoriza_so_com_categorias_que_o_usuario_tem_e_ignora_nomes_inventados()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var chat = new FakeChat(true, """{"itens":[{"n":1,"categoria":"Saúde"},{"n":2,"categoria":"Categoria Inventada"},{"n":3,"categoria":"Sem categoria"}]}""");

        var r = await new CategorizeStatementItems(t.Categories, t.Users, chat).ExecuteAsync(u,
            [new("PAGAMENTO CLINICA SAO JOSE", "Expense"), new("XPTO 123", "Expense"), new("PAGAMENTO DE SEGURO", "Expense")], default);

        Assert.Equal("Saúde", r[0].CategoryName);
        Assert.Null(r[1].CategoryId);
        Assert.Null(r[2].CategoryId);
    }

    [Fact]
    public async Task Ia_so_e_usada_se_for_local_e_em_lotes_pequenos()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var remote = new FakeChat(false, "{}");

        await Assert.ThrowsAsync<AiException>(() => new CategorizeStatementItems(t.Categories, t.Users, remote).ExecuteAsync(u, [new("X", "Expense")], default));
        Assert.Equal(0, remote.Calls); // nada saiu do servidor

        var local = new FakeChat(true, "{}");
        var many = Enumerable.Range(0, CategorizeStatementItems.MaxItems + 1).Select(i => new CategorizeItem($"D{i}", "Expense")).ToList();
        await Assert.ThrowsAsync<AiException>(() => new CategorizeStatementItems(t.Categories, t.Users, local).ExecuteAsync(u, many, default));
    }

    [Fact]
    public async Task Categoria_definida_pelo_usuario_para_um_pix_vale_nas_proximas_importacoes()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var leisure = (await t.Categories.ListVisibleAsync(u, default)).First(c => c.Name == "Lazer").Id;
        await new Contabilidade.Application.Transactions.CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock)
            .ExecuteAsync(u, new("expense", "Pix enviado - Maria Souza Lima", 50m, new(2026, 11, 3), "paid", leisure, null, null, null, null), default);

        var r = await new PreviewStatement(t.Transactions, t.Categories, t.Users, new NoPdf(), t.Clock).ExecuteAsync(u, InterCsv, null, default);

        Assert.Equal(leisure, r.Items[0].CategoryId); // a pessoa agora tem categoria
        Assert.Equal(StatementKind.PersonPix, r.Items[0].Kind);
    }

    [Fact]
    public void Pdf_com_datas_completas_trata_data_curta_no_inicio_da_linha_como_parte_da_descricao()
    {
        var text = "Período 01/01/2026 até 17/12/2026\n" +
            "05/01/2026 PAGAMENTO DE TARIFA ADIANT.DEPOSITANTE\n01/06\n-59,90\n" +
            "06/01/2026 PIX RECEBIDO CLIENTE LTDA 100,00\n";

        var r = BankStatementParser.ParsePdfText(text, 2026);

        Assert.Equal(2, r.Rows.Count);
        Assert.Equal("PAGAMENTO DE TARIFA ADIANT.DEPOSITANTE 01/06", r.Rows[0].Description);
        Assert.Equal(59.90m, r.Rows[0].Amount);
        Assert.Equal(new DateOnly(2026, 1, 5), r.Rows[0].Date);
    }
}
