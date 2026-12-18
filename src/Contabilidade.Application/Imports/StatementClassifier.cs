using System.Text.RegularExpressions;
using Contabilidade.Application.Categories;

namespace Contabilidade.Application.Imports;

/// <summary>
/// O que a linha do extrato representa, além de "entrou" ou "saiu". As três primeiras não são receita nem despesa de
/// verdade (o dinheiro só mudou de lugar ou a compra já está lançada no cartão), então vêm desmarcadas por padrão.
/// </summary>
public static class StatementKind
{
    public const string OwnTransfer = "OwnTransfer";   // transferência entre as contas do próprio usuário
    public const string CardInvoice = "CardInvoice";   // pagamento de fatura de cartão (as compras já estão nos cartões)
    public const string Investment = "Investment";     // aplicação/resgate (dinheiro guardado)
    public const string PersonPix = "PersonPix";       // PIX para/de pessoa: fica sem categoria até o usuário definir

    public static bool ExcludedByDefault(string? kind) => kind is OwnTransfer or CardInvoice or Investment;
}

public sealed class StatementClassifier
{
    private static readonly string[] InvestmentWords = ["aplicacao", "resgate", "cdb", "porquinho", "cripto", "tesouro", "fundo de invest"];

    // Marcas de empresa: PIX com elas não é "para pessoa" e pode ser categorizado normalmente.
    private static readonly HashSet<string> BusinessWords = [
        "ltda", "sa", "s/a", "eireli", "me", "mei", "epp", "comercio", "comercial", "mercado", "mercadinho", "supermercado", "supermercados",
        "suprmercados", "supr", "atacado", "atacadao", "posto", "combustiveis", "lubrificantes", "farmacia", "drogaria", "drogarias", "restaurante",
        "lanchonete", "padaria", "pizzaria", "hamburgueria", "sorveteria", "cafe", "bar", "instituicao", "pagamentos", "pagamento", "banco", "servicos",
        "solucoes", "tecnologia", "distribuidora", "loja", "lojas", "store", "shop", "clinica", "hospital", "laboratorio", "escola", "colegio",
        "faculdade", "universidade", "academia", "oficina", "auto", "pecas", "material", "construcao", "papelaria", "livraria", "otica", "imobiliaria",
        "seguros", "seguradora", "energia", "agua", "telecom", "telefonia", "internet", "ebanx", "ifood", "uber", "amazon", "magalu", "shopee",
        "mercadolivre", "mercadopago", "pagseguro", "picpay", "nubank", "stone", "cielo", "rede", "getnet", "sumup", "hinova", "csf", "empresa",
    ];

    private static readonly HashSet<string> Connectors = ["da", "das", "de", "do", "dos", "e"];
    private readonly string[] _ownTokens;

    public StatementClassifier(string? userName)
    {
        // Precisa de pelo menos duas palavras do nome para não confundir com qualquer "Francisco".
        var tokens = Tokens(userName ?? "").Where(t => t.Length >= 3 && !Connectors.Contains(t)).Distinct().ToArray();
        _ownTokens = tokens.Length >= 2 ? tokens : [];
    }

    /// <summary>Tipo da linha ou nulo quando é um lançamento comum.</summary>
    public string? Classify(string description)
    {
        var key = CategoryMapper.SortKey(description);
        var tokens = Tokens(description).ToHashSet();
        var isPix = tokens.Contains("pix") || tokens.Contains("ted") || tokens.Contains("doc") || key.Contains("transf");

        if (key.Contains("fatura")) return StatementKind.CardInvoice;
        if (isPix && _ownTokens.Length > 0 && _ownTokens.All(tokens.Contains)) return StatementKind.OwnTransfer;
        if (InvestmentWords.Any(key.Contains)) return StatementKind.Investment;
        if (tokens.Contains("pix") && !tokens.Overlaps(BusinessWords)) return StatementKind.PersonPix;
        return null;
    }

    private static IEnumerable<string> Tokens(string text) =>
        Regex.Split(CategoryMapper.SortKey(text), @"[^a-z0-9/]+").Where(t => t.Length > 0);
}
