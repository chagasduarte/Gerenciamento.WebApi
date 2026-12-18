using System.Globalization;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Application.Imports;
using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Investments;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Insights;

/// <param name="Severity">"alert" (agir já), "attention", "info" ou "good" (parabéns).</param>
/// <param name="MonthlySaving">Quanto dá para economizar por mês seguindo a dica, quando dá para estimar.</param>
public sealed record SavingsTipDto(string Id, string Severity, string Title, string Message, decimal? MonthlySaving, IReadOnlyList<AdviceFact> Facts);

public sealed record SavingsTipsDto(
    string ReferenceMonth, decimal Income, decimal Expenses, decimal? SavingRate, bool HasEnoughData, IReadOnlyList<SavingsTipDto> Tips);

/// <summary>
/// Dicas para gastar menos, calculadas em código sobre os últimos meses fechados do usuário (nada de IA nos números):
/// categorias que subiram em relação à média, supérfluos, assinaturas, juros e tarifas, taxa de poupança e reserva.
/// </summary>
public sealed class GetSavingsTips(
    ITransactionRepository transactions, ICategoryRepository categories, IAccountRepository accounts,
    IInvestmentRepository investments, IUserRepository users, IClock clock, IGoalRepository goals)
{
    private static readonly CultureInfo Br = new("pt-BR");
    // Palavra inteira (\b): "mora" não pode casar com "AMORA COSMETICOS", nem "iof" com outra palavra.
    private static readonly System.Text.RegularExpressions.Regex FeePattern = new(
        @"\b(juros|tarifas?|iof|multas?|mora|anuidade|encargos?|cheque especial)\b", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly string[] SubscriptionWords = ["netflix", "spotify", "disney", "prime video", "amazon prime", "hbo", "max ", "youtube", "deezer",
        "apple", "google one", "icloud", "globoplay", "paramount", "gympass", "totalpass", "assinatura", "clube", "smartfit", "academia"];
    private static readonly string[] Order = ["alert", "attention", "info", "good"];

    public async Task<SavingsTipsDto> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var refStart = new DateOnly(today.Year, today.Month, 1).AddMonths(-1); // último mês fechado
        var window = refStart.AddMonths(-5);                                    // 6 meses fechados
        var cats = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id);
        var user = await users.GetByIdAsync(userId, ct);
        var classifier = new StatementClassifier(user?.Name);
        // Dinheiro que só mudou de lugar (transferência entre as suas contas, fatura de cartão, aplicação/resgate) e
        // empréstimo recebido não são renda nem gasto: contá-los distorceria a renda, a poupança e as comparações.
        bool IsMovement(Transaction t)
        {
            var kind = classifier.Classify(t.Description);
            if (kind is StatementKind.OwnTransfer or StatementKind.CardInvoice or StatementKind.Investment) return true;
            var key = CategoryMapper.SortKey(t.Description);
            return t.Type == TransactionType.Income && (key.Contains("consignado") || key.Contains("emprestimo"));
        }
        var valid = (await transactions.ListRangeAsync(userId, window, today, ct))
            .Where(t => !t.IsSkipped && t.EffectiveDate <= today && !IsMovement(t)).ToList();

        bool InRef(Transaction t) => t.EffectiveDate.Year == refStart.Year && t.EffectiveDate.Month == refStart.Month;
        string NameOf(Transaction t) => t.CategoryId is { } id && cats.TryGetValue(id, out var c) ? c.Name : "Sem categoria";
        bool IsInvestmentCategory(Transaction t) => t.CategoryId is { } id && cats.TryGetValue(id, out var c) && CategoryMapper.SortKey(c.Name).StartsWith("investiment");

        var expenses = valid.Where(t => t.Type == TransactionType.Expense && !IsInvestmentCategory(t)).ToList();
        var refExpenses = expenses.Where(InRef).ToList();
        var refExpenseTotal = refExpenses.Sum(t => t.Amount);
        var refIncome = valid.Where(t => t.Type == TransactionType.Income && InRef(t)).Sum(t => t.Amount);
        var monthLabel = refStart.ToString("MMMM 'de' yyyy", Br);
        var rate = refIncome > 0 ? decimal.Round((refIncome - refExpenseTotal) / refIncome, 3) : (decimal?)null;

        if (refExpenseTotal <= 0)
            return new(monthLabel, refIncome, 0, rate, false,
                [new("sem-dados", "info", "Ainda faltam dados", $"Não encontrei despesas em {monthLabel}. Importe seus extratos ou lance seus gastos para eu poder sugerir onde economizar.", null, [])]);

        var tips = new List<SavingsTipDto>();

        // ---- 1) Categorias que subiram acima da média dos 3 meses anteriores
        var baseMonths = Enumerable.Range(1, 3).Select(i => refStart.AddMonths(-i)).ToList();
        var monthsWithData = baseMonths.Count(m => expenses.Any(t => t.EffectiveDate.Year == m.Year && t.EffectiveDate.Month == m.Month));
        if (monthsWithData > 0)
        {
            var rises = refExpenses.GroupBy(NameOf).Select(g =>
            {
                var current = g.Sum(t => t.Amount);
                var biggest = g.Max(t => t.Amount);
                var baselineBiggest = expenses.Where(t => NameOf(t) == g.Key && baseMonths.Any(m => m.Year == t.EffectiveDate.Year && m.Month == t.EffectiveDate.Month))
                    .Select(t => t.Amount).DefaultIfEmpty(0m).Max();
                var baseline = expenses.Where(t => NameOf(t) == g.Key && baseMonths.Any(m => m.Year == t.EffectiveDate.Year && m.Month == t.EffectiveDate.Month)).Sum(t => t.Amount) / monthsWithData;
                return (Name: g.Key, Current: current, Baseline: baseline, Biggest: biggest, BaselineBiggest: baselineBiggest);
            }).Where(x => x.Baseline > 0 && x.Current >= x.Baseline * 1.25m && x.Current - x.Baseline >= 100m
                          // aumento causado por um único lançamento muito maior que o habitual é gasto pontual, não hábito: não vira dica
                          && !(x.Biggest >= 500m && x.Biggest >= (x.Current - x.Baseline) * 0.6m && x.Biggest >= x.BaselineBiggest * 3m))
              .OrderByDescending(x => x.Current - x.Baseline).Take(3);
            foreach (var r in rises)
            {
                var pct = (int)Math.Round((r.Current / r.Baseline - 1) * 100);
                tips.Add(new($"sobe:{CategoryMapper.SortKey(r.Name)}", r.Current >= r.Baseline * 1.5m ? "alert" : "attention",
                    $"{r.Name} subiu {pct}%",
                    $"Em {monthLabel} você gastou {Money(r.Current)} em {r.Name}, {pct}% acima da sua média dos meses anteriores ({Money(r.Baseline)}). Voltar à média economizaria {Money(r.Current - r.Baseline)} por mês.",
                    r.Current - r.Baseline,
                    [new("Neste mês", Money(r.Current)), new("Média anterior", Money(r.Baseline))]));
            }
        }

        // ---- 2) Supérfluos acima do teto de referência (8% da renda)
        if (refIncome > 0)
        {
            var superfluous = refExpenses.Where(t => t.CategoryId is { } id && cats.TryGetValue(id, out var c) && c.Priority == CategoryPriority.Superfluous).Sum(t => t.Amount);
            var share = superfluous / refIncome;
            if (share >= 0.10m)
                tips.Add(new("superfluos", "attention", $"Gastos supérfluos: {(int)Math.Round(share * 100)}% da renda",
                    $"Categorias supérfluas somaram {Money(superfluous)} em {monthLabel}. Como referência, vale manter isso perto de 8% da renda ({Money(refIncome * 0.08m)}); a diferença é a sua folga para economizar.",
                    superfluous - refIncome * 0.08m,
                    [new("Supérfluos", Money(superfluous)), new("Renda do mês", Money(refIncome))]));
        }

        // ---- 3) Juros, tarifas e multas nos 6 meses
        var fees = expenses.Where(t => FeePattern.IsMatch(CategoryMapper.SortKey(t.Description))).ToList();
        if (fees.Sum(t => t.Amount) >= 50m)
        {
            var total = fees.Sum(t => t.Amount);
            var top = fees.GroupBy(t => StatementCategorizer.DescriptionKey(t.Description)).Select(g => (Name: g.First().Description, Sum: g.Sum(t => t.Amount)))
                .OrderByDescending(x => x.Sum).Take(3).ToList();
            tips.Add(new("juros-tarifas", total >= 300m ? "alert" : "attention", "Você está pagando juros e tarifas",
                $"Nos últimos 6 meses foram {Money(total)} em juros, tarifas e multas. É o gasto mais fácil de eliminar: negocie ou troque o pacote de tarifas, evite usar o limite da conta e pague contas antes do vencimento.",
                total / 6m, top.Select(x => new AdviceFact(Shorten(x.Name), Money(x.Sum))).ToList()));
        }

        // ---- 4) Assinaturas e cobranças recorrentes (3+ meses, valor estável; PIX não conta)
        var recurring = expenses.Where(t => !IsTransfer(t.Description))
            .GroupBy(t => StatementCategorizer.DescriptionKey(t.Description)).Where(g => g.Key.Length > 0)
            .Select(g =>
            {
                var months = g.Select(t => (t.EffectiveDate.Year, t.EffectiveDate.Month)).Distinct().Count();
                var avg = g.Average(t => t.Amount);
                var stable = g.All(t => Math.Abs(t.Amount - avg) <= avg * 0.15m);
                return (Name: g.OrderByDescending(t => t.EffectiveDate).First().Description, Months: months, Avg: avg, Stable: stable,
                    Known: SubscriptionWords.Any(CategoryMapper.SortKey(g.First().Description).Contains));
            }).Where(x => x.Months >= 3 && x.Stable && x.Avg >= 5m).OrderByDescending(x => x.Avg).ToList();
        var subscriptions = recurring.Where(x => x.Known).ToList();
        if (subscriptions.Count > 0)
        {
            var monthly = subscriptions.Sum(x => x.Avg);
            tips.Add(new("assinaturas", "info", $"{subscriptions.Count} assinatura(s) recorrente(s)",
                $"Você paga {Money(monthly)} por mês ({Money(monthly * 12)} por ano) em assinaturas. Revise quais você realmente usa; cancelar as esquecidas é economia imediata.",
                monthly, subscriptions.Take(5).Select(x => new AdviceFact(Shorten(x.Name), Money(x.Avg))).ToList()));
        }

        // ---- 5) Gasto sem categoria atrapalha a análise
        var uncategorized = refExpenses.Where(t => t.CategoryId is null).Sum(t => t.Amount);
        if (uncategorized >= 200m && uncategorized / refExpenseTotal >= 0.30m)
            tips.Add(new("sem-categoria", "info", $"{(int)Math.Round(uncategorized / refExpenseTotal * 100)}% dos gastos sem categoria",
                $"{Money(uncategorized)} dos gastos de {monthLabel} não têm categoria (muitos são PIX para pessoas). Categorize para as dicas ficarem mais precisas.",
                null, [new("Sem categoria", Money(uncategorized)), new("Total do mês", Money(refExpenseTotal))]));

        // ---- 6) Para onde foi o dinheiro
        var topCats = refExpenses.GroupBy(NameOf).Select(g => (Name: g.Key, Sum: g.Sum(t => t.Amount))).OrderByDescending(x => x.Sum).Take(3).ToList();
        tips.Add(new("top-categorias", "info", $"Para onde foi seu dinheiro em {monthLabel}",
            $"{topCats[0].Name} concentrou {(int)Math.Round(topCats[0].Sum / refExpenseTotal * 100)}% dos seus gastos ({Money(topCats[0].Sum)} de {Money(refExpenseTotal)}). Comece a economizar pelas maiores categorias.",
            null, topCats.Select(x => new AdviceFact(x.Name, $"{Money(x.Sum)} ({(int)Math.Round(x.Sum / refExpenseTotal * 100)}%)")).ToList()));

        // ---- 7) Taxa de poupança
        var goalSaved = valid.Where(t => t.GoalId is not null && t.Status == TransactionStatus.Paid && InRef(t)).Sum(t => t.Amount);
        List<AdviceFact> SavingFacts() => goalSaved > 0
            ? [new("Renda", Money(refIncome)), new("Despesas", Money(refExpenseTotal)), new("Guardado em objetivos", Money(goalSaved))]
            : [new("Renda", Money(refIncome)), new("Despesas", Money(refExpenseTotal))];
        if (rate is { } r2)
        {
            var pct = (int)Math.Round(r2 * 100);
            if (r2 < 0)
                tips.Add(new("poupanca", "alert", "Você gastou mais do que ganhou",
                    $"Em {monthLabel} as despesas ({Money(refExpenseTotal)}) passaram da renda ({Money(refIncome)}) em {Money(refExpenseTotal - refIncome)}. Isso consome reserva ou gera dívida; corte primeiro os supérfluos.",
                    refExpenseTotal - refIncome, SavingFacts()));
            else if (r2 < 0.10m)
                tips.Add(new("poupanca", "attention", $"Você poupou só {pct}% da renda",
                    $"Sobraram {Money(refIncome - refExpenseTotal)} de {Money(refIncome)} em {monthLabel}. Uma meta saudável é guardar de 10% a 20%: {Money(refIncome * 0.10m)} a {Money(refIncome * 0.20m)} por mês.",
                    refIncome * 0.10m - (refIncome - refExpenseTotal), SavingFacts()));
            else if (r2 >= 0.20m)
                tips.Add(new("poupanca", "good", $"Ótimo: você poupou {pct}% da renda",
                    $"Sobraram {Money(refIncome - refExpenseTotal)} em {monthLabel}. Mantenha o ritmo e coloque esse dinheiro para render (veja a tela de Contas).",
                    null, SavingFacts()));
        }

        // ---- 8) Reserva de emergência
        var avgMonthly = monthsWithData > 0
            ? new[] { refExpenseTotal }.Concat(baseMonths.Select(m => expenses.Where(t => t.EffectiveDate.Year == m.Year && t.EffectiveDate.Month == m.Month).Sum(t => t.Amount))).Where(v => v > 0).Average()
            : refExpenseTotal;
        var acc = await accounts.ListAsync(userId, ct);
        var inv = await investments.ListAsync(userId, ct);
        var reserve = acc.Sum(a => a.Balance) + inv.Where(i => i.Type == InvestmentType.FixedIncome).Sum(i => i.CurrentValue);
        if (acc.Count == 0 && inv.Count == 0)
            tips.Add(new("reserva", "info", "Cadastre suas contas e investimentos",
                "Sem saber quanto você tem guardado, não consigo avaliar sua reserva de emergência. Preencha a tela Contas.", null, []));
        else if (avgMonthly > 0)
        {
            var months = reserve / avgMonthly;
            var facts = new List<AdviceFact> { new("Guardado", Money(reserve)), new("Gasto médio mensal", Money(avgMonthly)), new("Cobertura", $"{months.ToString("0.#", Br)} mês(es)") };
            if (months < 1) tips.Add(new("reserva", "alert", "Reserva de emergência muito baixa", $"O que você tem em contas e renda fixa cobre {months.ToString("0.#", Br)} mês de despesas. A meta mínima são 3 meses ({Money(avgMonthly * 3)}).", null, facts));
            else if (months < 3) tips.Add(new("reserva", "attention", "Reserva de emergência abaixo de 3 meses", $"Sua reserva cobre {months.ToString("0.#", Br)} meses de despesas. A meta é de 3 a 6 meses ({Money(avgMonthly * 3)} a {Money(avgMonthly * 6)}).", null, facts));
            else if (months >= 6) tips.Add(new("reserva", "good", "Reserva de emergência sólida", $"Sua reserva cobre {months.ToString("0.#", Br)} meses de despesas. Dá para pensar em investir o excedente.", null, facts));
        }

        // ---- 9) Objetivos: ritmo da arrecadação em relação ao que falta até o prazo
        var behind = new List<SavingsTipDto>();
        var onTrack = 0;
        foreach (var g in await goals.ListAsync(userId, ct))
        {
            if (g.RemainingAmount <= 0) continue;
            var needed = g.MonthlyNeeded(today);
            var pace = g.Collecting ? g.CollectingAmount : g.MonthlyPlan;
            var deadlineLabel = g.Deadline.ToString("MMMM 'de' yyyy", Br);
            var facts = new List<AdviceFact> { new("Falta", Money(g.RemainingAmount)), new("Prazo", deadlineLabel) };
            if (needed is null)
                behind.Add(new($"objetivo:{g.Id}", "attention", $"Prazo do objetivo \"{g.Name}\" encerrou",
                    $"Faltam {Money(g.RemainingAmount)} e o prazo ({deadlineLabel}) já passou. Estenda o prazo ou faça um aporte para concluir.", null, facts));
            else if (pace < needed * 0.95m)
            {
                facts.Add(new(g.Collecting ? "Arrecadação" : "Plano mensal", Money(pace)));
                facts.Add(new("Necessário por mês", Money(needed.Value)));
                behind.Add(new($"objetivo:{g.Id}", "attention", $"Objetivo \"{g.Name}\" está abaixo do ritmo",
                    $"Para chegar em {deadlineLabel} é preciso guardar {Money(needed.Value)} por mês, mas {(g.Collecting ? "a arrecadação" : "o plano")} é de {Money(pace)}. "
                    + (g.Collecting ? "Recalcule a arrecadação com o valor necessário." : "Inicie a arrecadação com o valor necessário, na tela Objetivos."),
                    needed.Value - pace, facts));
            }
            else if (!g.Collecting)
                behind.Add(new($"objetivo:{g.Id}", "info", $"Automatize o objetivo \"{g.Name}\"",
                    $"Seu plano de {Money(pace)} por mês cobre o que falta até {deadlineLabel}. Inicie a arrecadação na tela Objetivos para as saídas serem criadas em Lançamentos todo mês.",
                    null, facts));
            else onTrack++;
        }
        tips.AddRange(behind.OrderByDescending(t => t.MonthlySaving ?? 0m).Take(3));
        if (onTrack > 0)
            tips.Add(new("objetivos-ok", "good", onTrack == 1 ? "Objetivo com arrecadação em dia" : $"{onTrack} objetivos com arrecadação em dia",
                "As saídas mensais cobrem o que falta até o prazo. Pague-as no vencimento para manter o ritmo.", null, []));

        return new(monthLabel, refIncome, refExpenseTotal, rate, true,
            tips.OrderBy(t => Array.IndexOf(Order, t.Severity)).ThenByDescending(t => t.MonthlySaving ?? 0m).ToList());
    }

    private static bool IsTransfer(string description)
    {
        var k = CategoryMapper.SortKey(description);
        return k.Contains("pix") || k.Contains("ted ") || k.Contains("transf");
    }

    private static string Shorten(string s) => s.Length > 40 ? s[..40] + "…" : s;
    private static string Money(decimal v) => v.ToString("C", Br);
}
