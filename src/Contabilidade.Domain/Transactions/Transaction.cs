using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Transactions;

public enum TransactionType { Income, Expense }
public enum TransactionStatus { Paid, Pending }

/// <summary>Uma parcela de uma compra parcelada.</summary>
public sealed record Installment(Guid GroupId, int Number, int Total);

/// <summary>Lançamento financeiro (equivale à tabela `transacoes` do sistema antigo).</summary>
public sealed class Transaction : Entity<Guid>, IAggregateRoot
{
    public Guid UserId { get; private set; }
    public TransactionType Type { get; private set; }
    public string Description { get; private set; } = default!;
    public decimal Amount { get; private set; }
    public DateOnly Date { get; private set; }
    public DateOnly PaymentDate { get; private set; }
    public TransactionStatus Status { get; private set; }
    public Guid? CardId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? SubcategoryId { get; private set; }
    public Guid? InstallmentGroupId { get; private set; }
    public int? InstallmentNumber { get; private set; }
    public int? InstallmentTotal { get; private set; }
    /// <summary>Id no sistema antigo; permite reimportar sem duplicar.</summary>
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Transaction() { }

    /// <summary>Compras no cartão contam na data do pagamento da fatura; as demais, na data do lançamento.</summary>
    public DateOnly EffectiveDate => CardId is null ? Date : PaymentDate;

    public decimal SignedAmount => Type == TransactionType.Income ? Amount : -Amount;

    /// <summary>Compras no cartão são alteradas pela fatura, não pela lista de lançamentos.</summary>
    public bool IsReadOnly => CardId is not null;

    /// <summary>Edita um lançamento avulso ou uma parcela (como no original, só este item muda).</summary>
    public void Update(TransactionType type, string? description, decimal amount, DateOnly date,
        TransactionStatus status, Guid? categoryId, Guid? subcategoryId)
    {
        EnsureEditable();
        var valid = Create(UserId, type, description, amount, date, null, status, null, null, null, CreatedAt, categoryId, subcategoryId);
        Type = valid.Type;
        Description = valid.Description;
        Amount = valid.Amount;
        Date = date;
        PaymentDate = date;
        Status = status;
        CategoryId = categoryId;
        SubcategoryId = subcategoryId;
    }

    /// <summary>Baixa: marca como pago ou recebido.</summary>
    public void MarkPaid()
    {
        EnsureEditable();
        Status = TransactionStatus.Paid;
    }

    /// <summary>Baixa feita pelo pagamento da fatura (a única forma de pagar uma compra no cartão).</summary>
    public void SettleFromInvoice()
    {
        if (CardId is null) throw new DomainException("Só compras no cartão são pagas pela fatura.");
        Status = TransactionStatus.Paid;
    }

    /// <summary>Compra no cartão: o valor muda só desta parcela e, depois de paga, não pode mudar.</summary>
    public void ChangeCardAmount(decimal amount)
    {
        if (CardId is null) throw new DomainException("Só compras no cartão são alteradas pela fatura.");
        if (Status == TransactionStatus.Paid && amount != Amount)
            throw new DomainException("O valor de uma parcela já paga não pode ser alterado.");
        if (amount <= 0 || amount > 1_000_000_000m) throw new DomainException("O valor deve ser maior que zero.");
        Amount = decimal.Round(amount, 2);
    }

    public void Describe(string? description)
    {
        description = description?.Trim();
        if (string.IsNullOrEmpty(description) || description.Length > 200)
            throw new DomainException("Informe a descrição (até 200 caracteres).");
        Description = description;
    }

    public void EnsureEditable()
    {
        if (IsReadOnly) throw new DomainException("Compras no cartão são alteradas pela fatura do cartão.");
    }

    public void SetCategory(Guid? categoryId, Guid? subcategoryId)
    {
        CategoryId = categoryId;
        SubcategoryId = subcategoryId;
    }

    public static Transaction Create(
        Guid userId, TransactionType type, string? description, decimal amount,
        DateOnly date, DateOnly? paymentDate, TransactionStatus status,
        Guid? cardId, Installment? installment, int? legacyId, DateTime now,
        Guid? categoryId = null, Guid? subcategoryId = null)
    {
        description = description?.Trim();
        if (string.IsNullOrEmpty(description) || description.Length > 200)
            throw new DomainException("Informe a descrição (até 200 caracteres).");
        if (amount <= 0 || amount > 1_000_000_000m)
            throw new DomainException("O valor deve ser maior que zero.");
        if (!Enum.IsDefined(type) || !Enum.IsDefined(status))
            throw new DomainException("Tipo ou status inválido.");
        if (installment is { Number: < 1 } or { Total: < 1 } || installment is not null && installment.Number > installment.Total)
            throw new DomainException("Parcela inválida.");

        return new Transaction
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            Description = description,
            Amount = decimal.Round(amount, 2),
            Date = date,
            PaymentDate = paymentDate ?? date,
            Status = status,
            CardId = cardId,
            CategoryId = categoryId,
            SubcategoryId = subcategoryId,
            InstallmentGroupId = installment?.GroupId,
            InstallmentNumber = installment?.Number,
            InstallmentTotal = installment?.Total,
            LegacyId = legacyId,
            CreatedAt = now
        };
    }
}
