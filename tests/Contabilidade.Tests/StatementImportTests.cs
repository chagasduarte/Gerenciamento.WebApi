using Contabilidade.Application.Imports;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;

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

        var preview = await new PreviewStatement(t.Transactions, t.Categories, t.Users).ExecuteAsync(u, csv, default);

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

        var preview = await new PreviewStatement(t.Transactions, t.Categories, t.Users)
            .ExecuteAsync(u, "Data;Descrição;Valor\n05/12/2026;STUDIO PILATES CENTRO 12/12;-200,00\n", default);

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
}
