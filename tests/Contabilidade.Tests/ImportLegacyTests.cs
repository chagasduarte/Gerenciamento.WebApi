using System.Text.Json;
using Contabilidade.Application.Legacy;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Tests;

public class ImportLegacyTests
{
    // Mesmo formato que tools/legacy-export.sql gera (json_build_object do Postgres).
    private const string Json = """
    {
      "user": { "id": 1, "email": "Chagas@Example.com", "nome": "Chagas" },
      "cards": [ { "id": 1, "nome": "Inter", "limite": 5645.00, "dia_fatura": 1, "dia_vencimento": 7 } ],
      "transactions": [
        { "id": 10, "tipo": "entrada", "descricao": "Salário", "valor": 5000.00, "data": "2026-08-07", "status": "pago",
          "cartaoid": null, "pagamento": "2026-08-07", "parcela_grupo_id": null, "parcela_numero": null, "parcela_total": null },
        { "id": 11, "tipo": "saida", "descricao": "MacBook - Parcela", "valor": 329.57, "data": "2026-09-01", "status": "pendente",
          "cartaoid": 1, "pagamento": "2026-09-07", "parcela_grupo_id": "11111111-2222-3333-4444-555555555555", "parcela_numero": 1, "parcela_total": 12 }
      ]
    }
    """;

    private static LegacyExport Parse(string json) => JsonSerializer.Deserialize<LegacyExport>(json)!;

    private static ImportLegacyData Importer(TestDb t) => new(t.Users, t.Cards, t.Transactions, t.Categories, t.Budgets, t.Goals, t.Loans, t.Clock);

    [Fact]
    public async Task Vincula_ao_usuario_novo_pelo_email_e_reaproveita_o_cartao_ja_cadastrado()
    {
        using var t = new TestDb();
        var user = await t.AddRegisteredUserAsync("chagas@example.com");
        var inter = Contabilidade.Domain.Cards.Card.Create(user.Id, "inter", 5645, 1, 7, DateTime.UtcNow); // cadastrado à mão
        await t.Cards.AddAsync(inter, default);
        await t.Cards.SaveChangesAsync(default);

        var summary = await Importer(t).ExecuteAsync(Parse(Json), null, default);

        Assert.Equal(new ImportSummary(0, 1, 2, 0), summary);
        var cards = await t.Db.Cards.ToListAsync();
        Assert.Single(cards);                                   // não duplicou o Inter
        Assert.Equal(1, cards[0].LegacyId);
        var txs = await t.Db.Transactions.ToListAsync();
        Assert.All(txs, x => Assert.Equal(user.Id, x.UserId));
        var parcela = txs.Single(x => x.LegacyId == 11);
        Assert.Equal(inter.Id, parcela.CardId);
        Assert.Equal(12, parcela.InstallmentTotal);
        Assert.Equal(TransactionStatus.Pending, parcela.Status);
        Assert.Equal(new DateOnly(2026, 9, 7), parcela.EffectiveDate);   // cartão → data do pagamento
    }

    [Fact]
    public async Task E_idempotente_rodar_duas_vezes_nao_duplica()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");

        await Importer(t).ExecuteAsync(Parse(Json), null, default);
        var second = await Importer(t).ExecuteAsync(Parse(Json), null, default);

        Assert.Equal(new ImportSummary(0, 0, 0, 2), second);
        Assert.Equal(2, await t.Db.Transactions.CountAsync());
        Assert.Equal(1, await t.Db.Cards.CountAsync());
    }

    [Fact]
    public async Task Cria_o_cartao_quando_nao_existe()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");

        var summary = await Importer(t).ExecuteAsync(Parse(Json), null, default);

        Assert.Equal(1, summary.CardsCreated);
        var card = await t.Db.Cards.SingleAsync();
        Assert.Equal((5645m, 1, 7), (card.Limit, card.InvoiceDay, card.DueDay));
    }

    [Fact]
    public async Task Email_sem_usuario_novo_falha_sem_gravar_nada()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("outra.pessoa@example.com");

        await Assert.ThrowsAsync<DomainException>(() => Importer(t).ExecuteAsync(Parse(Json), null, default));

        Assert.Equal(0, await t.Db.Transactions.CountAsync());
        Assert.Equal(0, await t.Db.Cards.CountAsync());
    }

    [Fact]
    public async Task Email_pode_ser_informado_manualmente()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("novo@example.com");

        var summary = await Importer(t).ExecuteAsync(Parse(Json), "novo@example.com", default);

        Assert.Equal(2, summary.TransactionsImported);
    }

    [Fact]
    public async Task Registro_invalido_cancela_a_importacao_inteira()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");
        var bad = Json.Replace("\"tipo\": \"saida\"", "\"tipo\": \"transferencia\"");

        await Assert.ThrowsAsync<DomainException>(() => Importer(t).ExecuteAsync(Parse(bad), null, default));

        Assert.Equal(0, await t.Db.Transactions.CountAsync());   // nem a primeira linha válida entrou
        Assert.Equal(0, await t.Db.Cards.CountAsync());
    }

    // Dois lançamentos com categoria: um na categoria padrão 1 (Alimentação) + subcategoria padrão 8 (Supermercado),
    // outro numa categoria e subcategoria criadas pelo usuário.
    private const string JsonWithCategories = """
    {
      "user": { "id": 1, "email": "chagas@example.com", "nome": "Chagas" },
      "cards": [],
      "categories": [
        { "id": 1, "nome": "Alimentação", "icone": "restaurant-outline", "cor": "#3880ff", "tipo": "despesa", "userid": null },
        { "id": 11, "nome": "Salário", "icone": "pricetag-outline", "cor": "#2dd36f", "tipo": "receita", "userid": 1 }
      ],
      "subcategories": [
        { "id": 8, "idcategoria": 1, "nome": "Supermercado", "icone": "cart-outline", "cor": "#3880ff", "userid": null },
        { "id": 15, "idcategoria": 11, "nome": "Extra", "icone": "pricetag-inline", "cor": "#119732", "userid": 1 }
      ],
      "transactions": [
        { "id": 20, "tipo": "saida", "descricao": "Feira", "valor": 80.00, "data": "2026-12-03", "status": "pago",
          "cartaoid": null, "pagamento": "2026-12-03", "parcela_grupo_id": null, "parcela_numero": null, "parcela_total": null,
          "idcategoria": 1, "idsubcategoria": 8 },
        { "id": 21, "tipo": "entrada", "descricao": "Bônus", "valor": 900.00, "data": "2026-12-05", "status": "pago",
          "cartaoid": null, "pagamento": "2026-12-05", "parcela_grupo_id": null, "parcela_numero": null, "parcela_total": null,
          "idcategoria": 11, "idsubcategoria": 15 }
      ]
    }
    """;

    [Fact]
    public async Task Importa_categorias_usando_as_padrao_do_sistema_e_criando_as_do_usuario()
    {
        using var t = new TestDb();
        var user = await t.AddRegisteredUserAsync("chagas@example.com");

        var summary = await Importer(t).ExecuteAsync(Parse(JsonWithCategories), null, default);

        Assert.Equal(1, summary.CategoriesCreated);        // só "Salário" é do usuário; "Alimentação" já é padrão
        Assert.Equal(1, summary.SubcategoriesCreated);     // "Extra"
        Assert.Equal(2, summary.TransactionsCategorized);
        var feira = t.Db.Transactions.Single(x => x.LegacyId == 20);
        Assert.Equal(Contabilidade.Domain.Categories.SystemCatalog.CategoryId(1), feira.CategoryId);
        Assert.Equal(Contabilidade.Domain.Categories.SystemCatalog.SubcategoryId(8), feira.SubcategoryId);
        var bonus = t.Db.Transactions.Single(x => x.LegacyId == 21);
        var salario = t.Db.Categories.Single(c => c.UserId == user.Id);
        Assert.Equal(salario.Id, bonus.CategoryId);
        Assert.Equal(Contabilidade.Domain.Categories.CategoryType.Income, salario.Type);
        Assert.Equal("Extra", t.Db.Subcategories.Single(s => s.UserId == user.Id).Name);
    }

    [Fact]
    public async Task Reimportar_completa_a_categoria_de_lancamentos_importados_antes_sem_duplicar()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");
        // 1ª importação: exportação antiga, sem categorias.
        var semCategorias = Parse(JsonWithCategories) with { Categories = null, Subcategories = null,
            Transactions = Parse(JsonWithCategories).Transactions.Select(x => x with { IdCategoria = null, IdSubcategoria = null }).ToList() };
        await Importer(t).ExecuteAsync(semCategorias, null, default);

        var second = await Importer(t).ExecuteAsync(Parse(JsonWithCategories), null, default);
        Assert.Equal(0, second.TransactionsImported);
        Assert.Equal(2, second.TransactionsSkipped);
        Assert.Equal(2, second.TransactionsCategorized);

        var third = await Importer(t).ExecuteAsync(Parse(JsonWithCategories), null, default);   // idempotente
        Assert.Equal(0, third.CategoriesCreated);
        Assert.Equal(0, third.SubcategoriesCreated);
        Assert.Equal(0, third.TransactionsCategorized);
        Assert.Equal(1, t.Db.Categories.Count(c => c.UserId != null));
    }

    [Fact]
    public async Task Referencia_a_categoria_ausente_na_exportacao_cancela_tudo()
    {
        using var t = new TestDb();
        await t.AddRegisteredUserAsync("chagas@example.com");
        var data = Parse(JsonWithCategories) with { Categories = [] , Subcategories = [] };

        await Assert.ThrowsAsync<Contabilidade.Domain.Common.DomainException>(() => Importer(t).ExecuteAsync(data, null, default));
        Assert.Empty(t.Db.Transactions);
    }
}
