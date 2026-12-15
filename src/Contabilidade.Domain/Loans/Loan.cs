using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Loans;

public enum LoanStatus { Active, PaidOff }
public enum InstallmentStatus { Pending, Paid }

/// <summary>Parcela prevista do contrato, já separada em amortização do principal e juros.</summary>
public sealed class LoanInstallment : Entity<Guid>
{
    public Guid LoanId { get; private set; }
    public int Number { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal OriginalAmount { get; private set; }
    public decimal PrincipalComponent { get; private set; }
    public decimal InterestComponent { get; private set; }
    public InstallmentStatus Status { get; private set; }

    private LoanInstallment() { }

    internal LoanInstallment(Guid loanId, int number, DateOnly dueDate, decimal original, decimal principal, decimal interest)
    {
        Id = Guid.NewGuid();
        LoanId = loanId;
        Number = number;
        DueDate = dueDate;
        OriginalAmount = original;
        PrincipalComponent = principal;
        InterestComponent = interest;
        Status = InstallmentStatus.Pending;
    }

    internal void MarkPaid() => Status = InstallmentStatus.Paid;
}

/// <summary>Pagamento (ou antecipação com desconto) de uma parcela.</summary>
public sealed class LoanPayment : Entity<Guid>
{
    public Guid LoanId { get; private set; }
    public Guid InstallmentId { get; private set; }
    public DateOnly PaymentDate { get; private set; }
    public decimal AmountPaid { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal PenaltyInterest { get; private set; }
    public string Method { get; private set; } = default!;

    private LoanPayment() { }

    internal LoanPayment(Guid loanId, Guid installmentId, DateOnly date, decimal paid, decimal discount, decimal penalty, string method)
    {
        Id = Guid.NewGuid();
        LoanId = loanId;
        InstallmentId = installmentId;
        PaymentDate = date;
        AmountPaid = paid;
        DiscountAmount = discount;
        PenaltyInterest = penalty;
        Method = method;
    }
}

/// <summary>Contrato de empréstimo ou financiamento (equivale às tabelas `loans`, `loan_installments` e `loan_payments`).</summary>
public sealed class Loan : Entity<Guid>, IAggregateRoot
{
    private readonly List<LoanInstallment> _installments = [];
    private readonly List<LoanPayment> _payments = [];

    public Guid UserId { get; private set; }
    public string Institution { get; private set; } = default!;
    public decimal Principal { get; private set; }
    /// <summary>Taxa mensal em percentual (1,85 = 1,85% a.m.).</summary>
    public decimal MonthlyRate { get; private set; }
    public LoanStatus Status { get; private set; }
    public DateOnly ContractedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyList<LoanInstallment> Installments => _installments;
    public IReadOnlyList<LoanPayment> Payments => _payments;

    private Loan() { }

    /// <summary>
    /// Cria o contrato e o cronograma: a cada parcela, juros = saldo × taxa e amortização = parcela − juros;
    /// a última parcela quita o saldo restante.
    /// </summary>
    public static Loan Contract(Guid userId, string? institution, decimal principal, decimal monthlyRate,
        int installments, decimal installmentAmount, DateOnly firstDueDate, DateOnly today, DateTime now)
    {
        institution = institution?.Trim();
        if (string.IsNullOrEmpty(institution) || institution.Length > 120)
            throw new DomainException("Instituição financeira é obrigatória (até 120 caracteres).");
        if (principal <= 0 || principal > 1_000_000_000m) throw new DomainException("O valor principal deve ser maior que zero.");
        if (installments is < 1 or > 360) throw new DomainException("A quantidade de parcelas deve ser um número inteiro entre 1 e 360.");
        if (installmentAmount <= 0 || installmentAmount > 1_000_000_000m) throw new DomainException("O valor da parcela deve ser maior que zero.");
        if (monthlyRate is < 0 or > 100) throw new DomainException("A taxa de juros mensal deve estar entre 0% e 100%.");

        var loan = new Loan
        {
            Id = Guid.NewGuid(), UserId = userId, Institution = institution, Principal = decimal.Round(principal, 2),
            MonthlyRate = decimal.Round(monthlyRate, 4), Status = LoanStatus.Active, ContractedAt = today, CreatedAt = now
        };
        var rate = monthlyRate / 100m;
        var balance = decimal.Round(principal, 2);
        installmentAmount = decimal.Round(installmentAmount, 2);

        for (var i = 1; i <= installments; i++)
        {
            decimal interest, amortization;
            if (rate > 0)
            {
                interest = decimal.Round(balance * rate, 2);
                amortization = decimal.Round(installmentAmount - interest, 2);
                if (amortization < 0) { amortization = 0; interest = installmentAmount; }
                if (i == installments || amortization > balance)
                {
                    amortization = balance;
                    interest = Math.Max(0, decimal.Round(installmentAmount - amortization, 2));
                }
            }
            else
            {
                interest = 0;
                amortization = i == installments ? balance : installmentAmount;
            }
            balance = Math.Max(0, decimal.Round(balance - amortization, 2));
            loan._installments.Add(new LoanInstallment(loan.Id, i, DueDate(firstDueDate, i - 1), installmentAmount, amortization, interest));
        }
        return loan;
    }

    /// <summary>Vencimento da parcela: mesmo dia dos meses seguintes, limitado ao último dia do mês (31/01 → 28/02).</summary>
    public static DateOnly DueDate(DateOnly first, int offset)
    {
        var month = first.AddDays(1 - first.Day).AddMonths(offset);
        return new DateOnly(month.Year, month.Month, Math.Min(first.Day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    public decimal TotalPaid => _payments.Sum(p => p.AmountPaid);
    public decimal TotalDiscounts => _payments.Sum(p => p.DiscountAmount);
    public decimal RemainingBalance => _installments.Where(i => i.Status != InstallmentStatus.Paid).Sum(i => i.OriginalAmount);

    /// <summary>Quita a parcela: valor pago = valor da parcela − desconto + multa/juros. Encerra o contrato na última.</summary>
    public LoanPayment Pay(Guid installmentId, decimal discount, decimal penalty, string? method, DateOnly date)
    {
        var installment = _installments.FirstOrDefault(i => i.Id == installmentId)
            ?? throw new NotFoundException("Parcela não encontrada para este empréstimo.");
        if (installment.Status == InstallmentStatus.Paid) throw new DomainException("Esta parcela já foi quitada.");
        method = method?.Trim();
        if (string.IsNullOrEmpty(method) || method.Length > 30) throw new DomainException("Método de pagamento é obrigatório (até 30 caracteres).");
        if (discount < 0) throw new DomainException("O valor de desconto não pode ser negativo.");
        if (penalty < 0) throw new DomainException("O valor de multa/juros não pode ser negativo.");
        if (discount > installment.OriginalAmount) throw new DomainException("O valor do desconto não pode ser superior ao valor da parcela.");

        discount = decimal.Round(discount, 2);
        penalty = decimal.Round(penalty, 2);
        var paid = decimal.Round(installment.OriginalAmount - discount + penalty, 2);
        if (paid <= 0) throw new DomainException("Valor pago deve ser maior que zero.");

        installment.MarkPaid();
        var payment = new LoanPayment(Id, installment.Id, date, paid, discount, penalty, method);
        _payments.Add(payment);
        if (_installments.All(i => i.Status == InstallmentStatus.Paid)) Status = LoanStatus.PaidOff;
        return payment;
    }
}

public interface ILoanRepository
{
    Task<List<Loan>> ListAsync(Guid userId, CancellationToken ct);
    /// <summary>Contrato do usuário com parcelas e pagamentos, rastreado para alteração.</summary>
    Task<Loan?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task AddAsync(Loan loan, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
