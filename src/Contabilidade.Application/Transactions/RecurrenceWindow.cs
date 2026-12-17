using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Application.Transactions;

/// <summary>
/// Mantém, para cada série mensal, uma janela de ocorrências pendentes à frente (hoje + 3 meses),
/// como o sistema original. Meses que já têm ocorrência (mesmo pulada) não são recriados.
/// </summary>
public sealed class RecurrenceWindow(ITransactionRepository transactions, IClock clock)
{
    public const int MonthsAhead = 3;

    public async Task EnsureAsync(Guid userId, DateOnly today, CancellationToken ct)
    {
        var all = await transactions.ListRecurringAsync(userId, ct);
        if (all.Count == 0) return;

        var created = new List<Transaction>();
        foreach (var series in all.GroupBy(t => t.RecurrenceId!.Value))
        {
            var ordered = series.OrderBy(t => t.Date).ThenBy(t => t.CreatedAt).ToList();
            var master = ordered.FirstOrDefault(t => t.Id == series.Key) ?? ordered[0];
            // Os novos meses seguem o dado mais recente da série (uma edição "desta e das próximas" vale para eles).
            var template = ordered.LastOrDefault(t => !t.IsSkipped) ?? master;
            var present = ordered.Select(t => MonthIndex(t.Date)).ToHashSet();
            var start = MonthIndex(master.Date);

            for (var i = 0; i <= MonthsAhead; i++)
            {
                var target = MonthIndex(today) + i;
                if (target < start || present.Contains(target)) continue;

                var date = CreateTransaction.AddMonthsClamped(master.Date, target - start);
                if (master.RecurrenceEnd is { } end && date > end) continue;

                var next = template.NextOccurrence(date, clock.UtcNow);
                created.Add(next);
                present.Add(target);
            }
        }

        if (created.Count == 0) return;
        await transactions.AddRangeAsync(created, ct);
        await transactions.SaveChangesAsync(ct);
    }

    private static int MonthIndex(DateOnly d) => d.Year * 12 + d.Month - 1;
}
