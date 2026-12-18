using System.Text;
using System.Text.RegularExpressions;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Application.Imports;

/// <summary>
/// Sugere a categoria de um lançamento do extrato: primeiro pelo que o próprio usuário já categorizou para a mesma
/// descrição (histórico), depois por palavras-chave comuns. Sem acerto, fica sem categoria (o usuário escolhe).
/// </summary>
public sealed class StatementCategorizer
{
    // palavra-chave na descrição -> nome da categoria padrão do sistema
    private static readonly (string Word, string Category)[] Keywords =
    [
        ("mercado", "Alimentação"), ("supermerc", "Alimentação"), ("padaria", "Alimentação"), ("ifood", "Alimentação"),
        ("restaurante", "Alimentação"), ("lanchonete", "Alimentação"), ("acougue", "Alimentação"), ("hortifruti", "Alimentação"),
        ("uber", "Transporte"), ("99app", "Transporte"), ("posto", "Transporte"), ("combust", "Transporte"),
        ("estaciona", "Transporte"), ("pedagio", "Transporte"), ("sem parar", "Transporte"),
        ("farmacia", "Saúde"), ("drogaria", "Saúde"), ("drogasil", "Saúde"), ("hospital", "Saúde"), ("clinica", "Saúde"), ("laborat", "Saúde"),
        ("netflix", "Lazer"), ("spotify", "Lazer"), ("cinema", "Lazer"), ("steam", "Lazer"), ("disney", "Lazer"), ("prime video", "Lazer"),
        ("aluguel", "Moradia"), ("condominio", "Moradia"), ("energia", "Moradia"), ("enel", "Moradia"), ("cemig", "Moradia"),
        ("sabesp", "Moradia"), ("copasa", "Moradia"), ("internet", "Moradia"), ("vivo", "Moradia"), ("claro", "Moradia"),
        ("escola", "Educação"), ("faculdade", "Educação"), ("curso", "Educação"), ("udemy", "Educação"), ("livraria", "Educação"),
    ];

    private readonly Dictionary<string, Guid> _history = [];
    private readonly Dictionary<string, Category> _byName;

    public StatementCategorizer(IEnumerable<Transaction> history, IEnumerable<Category> visibleCategories)
    {
        var categories = visibleCategories.ToList();
        _byName = categories.Where(c => c.Type == CategoryType.Expense)
            .GroupBy(c => CategoryMapper.SortKey(c.Name)).ToDictionary(g => g.Key, g => g.First());
        var valid = categories.Select(c => c.Id).ToHashSet();

        // Para cada descrição "normalizada", fica a categoria mais usada.
        foreach (var g in history.Where(t => t.CategoryId is { } id && valid.Contains(id))
                     .GroupBy(t => (Key: DescriptionKey(t.Description), t.Type)))
        {
            if (g.Key.Key.Length == 0) continue;
            _history[Compose(g.Key.Key, g.Key.Type)] = g.GroupBy(t => t.CategoryId!.Value).OrderByDescending(x => x.Count()).First().Key;
        }
    }

    public (Guid? Id, string? Name) Suggest(string description, bool isIncome, IReadOnlyDictionary<Guid, string> names, bool allowKeywords = true)
    {
        var type = isIncome ? TransactionType.Income : TransactionType.Expense;
        if (_history.TryGetValue(Compose(DescriptionKey(description), type), out var fromHistory))
            return (fromHistory, names.GetValueOrDefault(fromHistory));
        if (isIncome || !allowKeywords) return (null, null);

        var text = CategoryMapper.SortKey(description);
        foreach (var (word, categoryName) in Keywords)
            if (text.Contains(word) && _byName.TryGetValue(CategoryMapper.SortKey(categoryName), out var c))
                return (c.Id, c.Name);
        return (null, null);
    }

    /// <summary>Chave estável da descrição: sem acento, sem números e pontuação, só as 3 primeiras palavras.</summary>
    internal static string DescriptionKey(string description)
    {
        var words = Regex.Replace(CategoryMapper.SortKey(description), @"[^a-z ]+", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1).ToList();
        // Palavras que só dizem o tipo da operação ("pagamento de pix qr code ...") não identificam o destino.
        var specific = words.Where(w => !Generic.Contains(w)).ToList();
        return string.Join(' ', (specific.Count > 0 ? specific : words).Take(3));
    }

    private static readonly HashSet<string> Generic = ["pix", "enviado", "recebido", "pagamento", "pagto", "de", "da", "do", "qr", "code", "compra",
        "debito", "credito", "transferencia", "transf", "ted", "doc", "saida", "entrada", "efetuado", "devolvido"];

    private static string Compose(string key, TransactionType type) => $"{type}:{key}";
}
