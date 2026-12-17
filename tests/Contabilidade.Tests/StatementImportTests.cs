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

    [Fact]
    public async Task Importa_como_pago_valida_categoria_e_isola_usuarios()
    {
        using var t = new TestDb();
        var a = (await t.AddRegisteredUserAsync("a@example.com", "11144477735")).Id;
        var b = (await t.AddRegisteredUserAsync("b@example.com", "52998224725")).Id;
        var cats = await t.Categories.ListVisibleAsync(a, default);
        var food = cats.First(c => c.Name == "Alimentação").Id;
        var import = new ImportStatement(t.Transactions, t.Categories, t.Users, t.Clock);

        var r = await import.ExecuteAsync(a, [new("expense", "Mercado", 100m, new(2026, 12, 3), food), new("income", "Salário", 5000m, new(2026, 12, 5), null)], default);

        Assert.Equal(2, r.Created);
        var saved = await t.Transactions.ListRangeAsync(a, new(2026, 12, 1), new(2026, 12, 31), default);
        Assert.All(saved, x => Assert.Equal(TransactionStatus.Paid, x.Status));
        Assert.Empty(await t.Transactions.ListRangeAsync(b, new(2026, 12, 1), new(2026, 12, 31), default));
        // categoria de despesa em uma entrada é recusada, e nada é gravado
        await Assert.ThrowsAsync<DomainException>(() => import.ExecuteAsync(a, [new("income", "X", 10m, new(2026, 12, 6), food)], default));
        await Assert.ThrowsAsync<DomainException>(() => import.ExecuteAsync(a, [], default));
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
        Assert.NotNull(r.Warning); // a segunda linha não tem sinal: tipo deduzido pela descrição, com aviso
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
}
