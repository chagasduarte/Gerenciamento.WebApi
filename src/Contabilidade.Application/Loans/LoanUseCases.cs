using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Loans;

public sealed record LoanDto(Guid Id, string Institution, decimal Principal, decimal MonthlyRate, string Status, DateOnly ContractedAt);

public sealed record LoanInstallmentDto(
    Guid Id, int Number, DateOnly DueDate, decimal Amount, decimal Principal, decimal Interest, string Status,
    DateOnly? PaidAt = null, decimal? AmountPaid = null);

/// <param name="TotalPaid">Desembolso acumulado.</param>
/// <param name="TotalDiscounts">Economia obtida com antecipações.</param>
/// <param name="RemainingBalance">Soma das parcelas ainda não quitadas.</param>
public sealed record LoanDetailDto(
    LoanDto Loan, decimal TotalPaid, decimal TotalDiscounts, decimal RemainingBalance, IReadOnlyList<LoanInstallmentDto> Installments);

public sealed record CreateLoanCommand(
    string? Institution, decimal Principal, decimal MonthlyRate, int Installments, decimal InstallmentAmount, DateOnly FirstDueDate);

public sealed record PayInstallmentCommand(decimal Discount, decimal Penalty, string? Method, DateOnly? PaymentDate);

internal static class LoanMapper
{
    public static LoanDto ToDto(Loan l) => new(l.Id, l.Institution, l.Principal, l.MonthlyRate, l.Status.ToString(), l.ContractedAt);

    public static LoanDetailDto ToDetail(Loan l)
    {
        var payments = l.Payments.GroupBy(p => p.InstallmentId).ToDictionary(g => g.Key, g => g.Last());
        return new(ToDto(l), l.TotalPaid, l.TotalDiscounts, l.RemainingBalance,
            l.Installments.OrderBy(i => i.Number)
                .Select(i => new LoanInstallmentDto(i.Id, i.Number, i.DueDate, i.OriginalAmount, i.PrincipalComponent, i.InterestComponent, i.Status.ToString(),
                    payments.TryGetValue(i.Id, out var p) ? p.PaymentDate : null, payments.TryGetValue(i.Id, out var q) ? q.AmountPaid : null))
                .ToList());
    }
}

public sealed class ListLoans(ILoanRepository loans, IUserRepository users)
{
    public async Task<IReadOnlyList<LoanDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        return (await loans.ListAsync(userId, ct)).Select(LoanMapper.ToDto).ToList();
    }
}

public sealed class GetLoan(ILoanRepository loans, IUserRepository users)
{
    public async Task<LoanDetailDto> ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        return LoanMapper.ToDetail(await loans.GetAsync(id, userId, ct) ?? throw new NotFoundException("Empréstimo não encontrado."));
    }
}

public sealed class CreateLoan(ILoanRepository loans, IUserRepository users, IClock clock)
{
    public async Task<LoanDetailDto> ExecuteAsync(Guid userId, CreateLoanCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var loan = Loan.Contract(userId, cmd.Institution, cmd.Principal, cmd.MonthlyRate, cmd.Installments,
            cmd.InstallmentAmount, cmd.FirstDueDate, DateOnly.FromDateTime(clock.UtcNow), clock.UtcNow);
        await loans.AddAsync(loan, ct);
        await loans.SaveChangesAsync(ct);
        return LoanMapper.ToDetail(loan);
    }
}

/// <summary>Quita (ou antecipa) uma parcela e registra a saída paga em Lançamentos, na mesma transação.</summary>
public sealed class PayLoanInstallment(ILoanRepository loans, ITransactionRepository transactions, IUserRepository users, IClock clock)
{
    public async Task<LoanDetailDto> ExecuteAsync(Guid userId, Guid loanId, Guid installmentId, PayInstallmentCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var loan = await loans.GetAsync(loanId, userId, ct) ?? throw new NotFoundException("Empréstimo não encontrado.");
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var date = cmd.PaymentDate ?? today;
        if (date > today) throw new DomainException("A data do pagamento não pode ser futura.");
        if (date.Year < 2000) throw new DomainException("Data do pagamento inválida.");
        var number = loan.Installments.FirstOrDefault(i => i.Id == installmentId)?.Number;
        var payment = loan.Pay(installmentId, cmd.Discount, cmd.Penalty, cmd.Method, date);

        var expense = Transaction.Create(userId, TransactionType.Expense,
            $"Parcela Empréstimo #{number} - {loan.Institution}", payment.AmountPaid, date, date,
            TransactionStatus.Paid, null, null, null, clock.UtcNow);
        await transactions.AddRangeAsync([expense], ct);
        // Os repositórios compartilham o mesmo contexto: um único SaveChanges grava tudo ou nada.
        await loans.SaveChangesAsync(ct);
        return LoanMapper.ToDetail(loan);
    }
}

/// <summary>
/// Exclui o contrato com suas parcelas e o histórico de pagamentos. As despesas já lançadas ao pagar parcelas ficam em
/// Lançamentos: o dinheiro de fato saiu, então elas não são apagadas junto.
/// </summary>
public sealed class DeleteLoan(ILoanRepository loans, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var loan = await loans.GetAsync(id, userId, ct) ?? throw new NotFoundException("Empréstimo não encontrado.");
        loans.Remove(loan);
        await loans.SaveChangesAsync(ct);
    }
}
