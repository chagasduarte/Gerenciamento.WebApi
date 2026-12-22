using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Application.Goals;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Transactions;

public sealed record TransactionDto(
    Guid Id, string Type, string Description, decimal Amount, DateOnly Date, string Status,
    Guid? CardId, string? CardName, Guid? InstallmentGroupId, int? InstallmentNumber, int? InstallmentTotal,
    Guid? CategoryId, Guid? SubcategoryId, string? Category, bool IsReadOnly,
    bool IsRecurring = false, Guid? RecurrenceId = null, DateOnly? RecurrenceEnd = null,
    decimal? PlannedAmount = null, Guid? GoalId = null, DateOnly? SettledOn = null);

/// <summary>Totais do mês inteiro (não dependem dos filtros da tela). Saídas incluem o cartão.</summary>
public sealed record TransactionTotalsDto(
    decimal Income, decimal IncomePaid, decimal IncomePending,
    decimal Expense, decimal ExpensePaid, decimal ExpensePending,
    decimal Card, decimal CardPaid, decimal CardPending, int PendingCount);

public sealed record TransactionListDto(IReadOnlyList<TransactionDto> Items, TransactionTotalsDto Totals);

/// <param name="Installments">Quantidade de parcelas (só para saídas); 1 ou nulo = à vista.</param>
/// <param name="InstallmentAmount">Valor de cada parcela; se omitido, é o total dividido pela quantidade.</param>
public sealed record CreateTransactionCommand(
    string Type, string Description, decimal Amount, DateOnly Date, string? Status,
    Guid? CategoryId, Guid? SubcategoryId, Guid? CardId, int? Installments, decimal? InstallmentAmount,
    string? Recurrence = null, DateOnly? RecurrenceEnd = null);

/// <param name="UpdateMode">"single" (padrão) ou "allfuture": também as próximas ocorrências pendentes da série.</param>
public sealed record UpdateTransactionCommand(
    string Type, string Description, decimal Amount, DateOnly Date, string Status,
    Guid? CategoryId, Guid? SubcategoryId, string? UpdateMode = null, DateOnly? SettledOn = null);

internal sealed class TransactionContext(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards)
{
    public static TransactionType ParseType(string? v) =>
        Enum.TryParse<TransactionType>(v, true, out var t) && Enum.IsDefined(t)
            ? t : throw new DomainException("Tipo deve ser entrada ou saída.");

    public static TransactionStatus ParseStatus(string? v) =>
        Enum.TryParse<TransactionStatus>(v, true, out var s) && Enum.IsDefined(s)
            ? s : throw new DomainException("Situação deve ser pendente ou pago.");

    /// <summary>A categoria deve ser do usuário ou padrão; a subcategoria deve pertencer a ela.</summary>
    public async Task ValidateCategoryAsync(Guid userId, Guid? categoryId, Guid? subcategoryId, CancellationToken ct)
    {
        if (categoryId is null)
        {
            if (subcategoryId is not null) throw new DomainException("Informe a categoria da subcategoria.");
            return;
        }
        var cat = await categories.GetCategoryAsync(categoryId.Value, ct);
        if (cat is null || (cat.UserId is not null && cat.UserId != userId))
            throw new DomainException("Categoria inválida.");
        if (subcategoryId is null) return;
        var sub = await categories.GetSubcategoryAsync(subcategoryId.Value, ct);
        if (sub is null || sub.CategoryId != categoryId || (sub.UserId is not null && sub.UserId != userId))
            throw new DomainException("Subcategoria inválida para esta categoria.");
    }

    public async Task<Card> GetCardAsync(Guid userId, Guid cardId, CancellationToken ct) =>
        await cards.GetAsync(cardId, userId, ct) ?? throw new DomainException("Cartão inválido.");

    public async Task<Transaction> GetAsync(Guid userId, Guid id, CancellationToken ct) =>
        await transactions.GetAsync(id, userId, ct) ?? throw new NotFoundException("Lançamento não encontrado.");
}

public sealed class ListMonthTransactions(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IUserRepository users,
    RecurrenceWindow recurrence, IClock clock)
{
    public async Task<TransactionListDto> ExecuteAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        if (year is < 2000 or > 2100) throw new DomainException("Ano inválido.");
        if (month is < 1 or > 12) throw new DomainException("Mês inválido.");
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        await recurrence.EnsureAsync(userId, DateOnly.FromDateTime(clock.UtcNow), ct, new DateOnly(year, month, 1));

        var list = await transactions.ListMonthAsync(userId, year, month, ct);
        var categoryNames = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        var subNames = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id, s => s.Name);
        var cardNames = (await cards.ListByUserAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);

        string? LabelOf(Transaction t) =>
            t.SubcategoryId is { } s && subNames.TryGetValue(s, out var sn) ? sn
            : t.CategoryId is { } c && categoryNames.TryGetValue(c, out var cn) ? cn : null;

        var items = list
            .OrderByDescending(t => t.EffectiveDate).ThenByDescending(t => t.CreatedAt)
            .Select(t => new TransactionDto(
                t.Id, t.Type.ToString(), t.Description, t.Amount, t.Date, t.Status.ToString(),
                t.CardId, t.CardId is { } id && cardNames.TryGetValue(id, out var n) ? n : null,
                t.InstallmentGroupId, t.InstallmentNumber, t.InstallmentTotal,
                t.CategoryId, t.SubcategoryId, LabelOf(t), t.IsReadOnly, t.IsRecurring, t.RecurrenceId, t.RecurrenceEnd, t.PlannedAmount, t.GoalId, t.SettledOn))
            .ToList();

        decimal Sum(Func<Transaction, bool> where) => list.Where(where).Sum(t => t.Amount);
        bool Inc(Transaction t) => t.Type == TransactionType.Income;
        bool Exp(Transaction t) => t.Type == TransactionType.Expense;
        bool Paid(Transaction t) => t.Status == TransactionStatus.Paid;
        bool Card(Transaction t) => Exp(t) && t.CardId is not null;

        var totals = new TransactionTotalsDto(
            Sum(Inc), Sum(t => Inc(t) && Paid(t)), Sum(t => Inc(t) && !Paid(t)),
            Sum(Exp), Sum(t => Exp(t) && Paid(t)), Sum(t => Exp(t) && !Paid(t)),
            Sum(Card), Sum(t => Card(t) && Paid(t)), Sum(t => Card(t) && !Paid(t)),
            list.Count(t => !Paid(t)));
        return new TransactionListDto(items, totals);
    }
}

public sealed class CreateTransaction(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards,
    IUserRepository users, IClock clock)
{
    private const int InitialOccurrences = 3;
    /// <summary>Com "Repetir até", cria todas as ocorrências até a data (limite de meses a partir do primeiro).</summary>
    private const int MaxSeriesMonths = 60;

    private const int MaxInstallments = 420;

    public async Task<IReadOnlyList<TransactionDto>> ExecuteAsync(Guid userId, CreateTransactionCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var ctx = new TransactionContext(transactions, categories, cards);

        var type = TransactionContext.ParseType(cmd.Type);
        var count = cmd.Installments ?? 1;
        if (count is < 1 or > MaxInstallments) throw new DomainException("Quantidade de parcelas inválida.");
        if (type == TransactionType.Income && (count > 1 || cmd.CardId is not null))
            throw new DomainException("Só saídas podem ser parceladas ou pagas no cartão.");

        await ctx.ValidateCategoryAsync(userId, cmd.CategoryId, cmd.SubcategoryId, ct);
        var card = cmd.CardId is { } cardId ? await ctx.GetCardAsync(userId, cardId, ct) : null;

        if (string.Equals(cmd.Recurrence, "monthly", StringComparison.OrdinalIgnoreCase))
            return await CreateSeriesAsync(userId, type, cmd, card, count, ct);
        if (!string.IsNullOrWhiteSpace(cmd.Recurrence) && !string.Equals(cmd.Recurrence, "none", StringComparison.OrdinalIgnoreCase))
            throw new DomainException("Recorrência inválida.");

        // No cartão e nas parcelas, tudo nasce pendente; à vista vale a situação escolhida (padrão: pendente).
        var status = card is not null || count > 1
            ? TransactionStatus.Pending
            : cmd.Status is null ? TransactionStatus.Pending : TransactionContext.ParseStatus(cmd.Status);

        var perInstallment = decimal.Round(cmd.Amount / count, 2);
        if (count > 1 && cmd.InstallmentAmount is { } informed && Math.Abs(perInstallment - informed) > 0.05m)
            throw new DomainException("Valor das parcelas não confere com o valor total.");
        var installmentValue = count > 1 ? cmd.InstallmentAmount ?? perInstallment : cmd.Amount;

        var groupId = count > 1 ? Guid.NewGuid() : (Guid?)null;
        var created = new List<Transaction>(count);
        for (var i = 0; i < count; i++)
        {
            var date = AddMonthsClamped(cmd.Date, i);
            created.Add(Transaction.Create(
                userId, type, cmd.Description, installmentValue, date,
                card is null ? null : InvoiceDate(date, card.InvoiceDay),
                status, card?.Id,
                groupId is null ? null : new Installment(groupId.Value, i + 1, count),
                null, clock.UtcNow, cmd.CategoryId, cmd.SubcategoryId));
        }

        await transactions.AddRangeAsync(created, ct);
        await transactions.SaveChangesAsync(ct);
        return await ToDtos(userId, created, card, ct);
    }

    /// <summary>Série mensal: o primeiro lançamento (mestre) e as próximas ocorrências, sempre pendentes.</summary>
    private async Task<IReadOnlyList<TransactionDto>> CreateSeriesAsync(
        Guid userId, TransactionType type, CreateTransactionCommand cmd, Card? card, int count, CancellationToken ct)
    {
        if (card is not null || count > 1) throw new DomainException("Lançamentos recorrentes não podem ser no cartão nem parcelados.");

        var master = Transaction.Create(userId, type, cmd.Description, cmd.Amount, cmd.Date, null,
            TransactionStatus.Pending, null, null, null, clock.UtcNow, cmd.CategoryId, cmd.SubcategoryId);
        master.StartSeries(cmd.RecurrenceEnd);

        var created = new List<Transaction> { master };
        var occurrences = cmd.RecurrenceEnd is null ? InitialOccurrences : MaxSeriesMonths;
        for (var i = 1; i <= occurrences; i++)
        {
            var date = AddMonthsClamped(cmd.Date, i);
            if (cmd.RecurrenceEnd is { } end && date > end) break;
            created.Add(master.NextOccurrence(date, clock.UtcNow));
        }

        await transactions.AddRangeAsync(created, ct);
        await transactions.SaveChangesAsync(ct);
        return await ToDtos(userId, created, null, ct);
    }

    /// <summary>Mesmo dia nos meses seguintes; em meses mais curtos, o último dia.</summary>
    internal static DateOnly AddMonthsClamped(DateOnly date, int months)
    {
        var first = new DateOnly(date.Year, date.Month, 1).AddMonths(months);
        return new DateOnly(first.Year, first.Month, Math.Min(date.Day, DateTime.DaysInMonth(first.Year, first.Month)));
    }

    /// <summary>Compra a partir do dia de fechamento cai na fatura do mês seguinte (regra do original).</summary>
    internal static DateOnly InvoiceDate(DateOnly purchase, int invoiceDay)
    {
        var month = new DateOnly(purchase.Year, purchase.Month, 1);
        if (purchase.Day >= invoiceDay) month = month.AddMonths(1);
        return new DateOnly(month.Year, month.Month, Math.Min(invoiceDay, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    private async Task<IReadOnlyList<TransactionDto>> ToDtos(Guid userId, List<Transaction> list, Card? card, CancellationToken ct)
    {
        var subs = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id, s => s.Name);
        var cats = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        return list.Select(t => new TransactionDto(
            t.Id, t.Type.ToString(), t.Description, t.Amount, t.Date, t.Status.ToString(),
            t.CardId, card?.Name, t.InstallmentGroupId, t.InstallmentNumber, t.InstallmentTotal,
            t.CategoryId, t.SubcategoryId,
            t.SubcategoryId is { } s && subs.TryGetValue(s, out var sn) ? sn
                : t.CategoryId is { } c && cats.TryGetValue(c, out var cn) ? cn : null,
            t.IsReadOnly, t.IsRecurring, t.RecurrenceId, t.RecurrenceEnd, t.PlannedAmount, t.GoalId, t.SettledOn)).ToList();
    }
}

public sealed class UpdateTransaction(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IUserRepository users, IClock clock)
{
    public async Task ExecuteAsync(Guid userId, Guid id, UpdateTransactionCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var ctx = new TransactionContext(transactions, categories, cards);
        var tx = await ctx.GetAsync(userId, id, ct);
        await ctx.ValidateCategoryAsync(userId, cmd.CategoryId, cmd.SubcategoryId, ct);
        var type = TransactionContext.ParseType(cmd.Type);
        if (tx.GoalId is not null && (tx.Status == TransactionStatus.Paid || TransactionContext.ParseStatus(cmd.Status) != tx.Status))
            throw new DomainException("Saídas de objetivo são pagas pelo botão Pagar e, depois de pagas, não podem ser alteradas.");
        if (cmd.SettledOn is { } settled) SettlementDate.Validate(settled, DateOnly.FromDateTime(clock.UtcNow));
        tx.Update(type, cmd.Description, cmd.Amount, cmd.Date,
            TransactionContext.ParseStatus(cmd.Status), cmd.CategoryId, cmd.SubcategoryId, cmd.SettledOn);

        if (string.Equals(cmd.UpdateMode, "allfuture", StringComparison.OrdinalIgnoreCase))
        {
            if (!tx.IsRecurring) throw new DomainException("Só lançamentos recorrentes têm \"próximas ocorrências\".");
            var later = (await transactions.ListRecurringAsync(userId, ct))
                .Where(t => t.RecurrenceId == tx.RecurrenceId && t.Id != tx.Id && !t.IsSkipped
                    && t.Status == TransactionStatus.Pending && t.Date > tx.Date);
            foreach (var t in later) t.ApplyToSeries(type, cmd.Description, cmd.Amount, cmd.CategoryId, cmd.SubcategoryId);
        }
        await transactions.SaveChangesAsync(ct);
    }
}

internal static class SettlementDate
{
    /// <summary>O dia do pagamento não pode ser futuro. Um dia de folga: o relógio do servidor é UTC e o usuário pode estar já no dia seguinte.</summary>
    public static void Validate(DateOnly day, DateOnly today)
    {
        if (day > today.AddDays(1)) throw new DomainException("A data do pagamento não pode ser futura.");
        if (day.Year < 2000) throw new DomainException("Data do pagamento inválida.");
    }
}

public sealed class SettleTransaction(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IUserRepository users,
    RecurrenceWindow recurrence, IClock clock, IGoalRepository goals, GoalCollection goalCollection)
{
    /// <param name="actualAmount">Valor realmente pago/recebido; omitido, vale o programado.</param>
    /// <param name="leaveRemainderPending">
    /// Com valor menor que o programado, em vez de tratar a diferença como economia, paga só o informado e deixa o
    /// restante como um novo lançamento pendente (pagamento parcial). Sem efeito se o valor não for menor.
    /// </param>
    public Task ExecuteAsync(Guid userId, Guid id, decimal? actualAmount, CancellationToken ct) =>
        ExecuteAsync(userId, id, actualAmount, false, null, ct);

    /// <param name="paymentDate">Dia em que o pagamento/recebimento foi efetivado; omitido, vale hoje. Não pode ser futuro.</param>
    public async Task ExecuteAsync(Guid userId, Guid id, decimal? actualAmount, bool leaveRemainderPending, DateOnly? paymentDate, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await new TransactionContext(transactions, categories, cards).GetAsync(userId, id, ct);
        var wasPending = tx.Status == TransactionStatus.Pending;
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var day = paymentDate ?? today;
        SettlementDate.Validate(day, today);
        if (leaveRemainderPending && wasPending && actualAmount is { } partial && partial > 0 && decimal.Round(partial, 2) < tx.Amount)
        {
            await transactions.AddRangeAsync([tx.PayPartially(partial, clock.UtcNow, day)], ct);
        }
        else
        {
            tx.MarkPaid(actualAmount, day);
        }
        // Saída de arrecadação: o valor realmente pago entra no guardado do objetivo (na mesma gravação).
        if (wasPending && tx.GoalId is { } goalId && await goals.GetAsync(goalId, userId, ct) is { } goal)
        {
            goal.Contribute(tx.Amount);
            await goalCollection.StopIfReachedAsync(userId, goal, ct);
        }
        await transactions.SaveChangesAsync(ct);
        await recurrence.EnsureAsync(userId, DateOnly.FromDateTime(clock.UtcNow), ct);
    }
}

public sealed class SkipTransaction(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IUserRepository users)
{
    /// <summary>Pula esta ocorrência de uma série; as próximas continuam.</summary>
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await new TransactionContext(transactions, categories, cards).GetAsync(userId, id, ct);
        if (!tx.IsRecurring) throw new DomainException("Só ocorrências de lançamentos recorrentes podem ser puladas.");
        tx.Skip();
        await transactions.SaveChangesAsync(ct);
    }
}

public sealed class DeleteTransaction(
    ITransactionRepository transactions, ICategoryRepository categories, ICardRepository cards, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await new TransactionContext(transactions, categories, cards).GetAsync(userId, id, ct);
        tx.EnsureEditable();
        if (tx.GoalId is not null && tx.Status == TransactionStatus.Paid)
            throw new DomainException("Esta saída já foi guardada no objetivo e não pode ser excluída. Ajuste o valor guardado no próprio objetivo.");
        // Numa série, apagar de verdade faria a janela recriar o mês: a ocorrência é cancelada (some das listas).
        if (tx.IsRecurring) tx.CancelOccurrence();
        else transactions.Remove(tx);
        await transactions.SaveChangesAsync(ct);
    }
}
