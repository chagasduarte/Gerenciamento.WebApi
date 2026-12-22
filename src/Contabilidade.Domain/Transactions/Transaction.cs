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
    /// <summary>Valor reservado antes da baixa, guardado só quando o valor pago foi diferente (a conta veio maior ou menor).</summary>
    public decimal? PlannedAmount { get; private set; }
    public DateOnly Date { get; private set; }
    public DateOnly PaymentDate { get; private set; }
    /// <summary>Dia em que a baixa (pagamento/recebimento) foi efetivada. Vazio nos lançamentos sem baixa e nos anteriores a este campo.</summary>
    public DateOnly? SettledOn { get; private set; }
    public TransactionStatus Status { get; private set; }
    public Guid? CardId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? SubcategoryId { get; private set; }
    /// <summary>Série de recorrência mensal; o id da série é o do primeiro lançamento (o "mestre").</summary>
    public Guid? RecurrenceId { get; private set; }
    /// <summary>Último mês em que a série gera lançamentos (opcional).</summary>
    public DateOnly? RecurrenceEnd { get; private set; }
    /// <summary>Ocorrência pulada/cancelada: some das listas e não é recriada.</summary>
    public bool IsSkipped { get; private set; }
    public Guid? InstallmentGroupId { get; private set; }
    public int? InstallmentNumber { get; private set; }
    public int? InstallmentTotal { get; private set; }
    /// <summary>Saída gerada pela arrecadação de um objetivo; ao ser paga, o valor entra no guardado do objetivo.</summary>
    public Guid? GoalId { get; private set; }
    /// <summary>Id no sistema antigo; permite reimportar sem duplicar.</summary>
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Transaction() { }

    /// <summary>Compras no cartão contam na data do pagamento da fatura; as demais, na data do lançamento.</summary>
    /// <remarks>Sem cartão, vale o dia da baixa quando existe; a <see cref="Date"/> segue sendo a data programada (âncora das séries recorrentes).</remarks>
    public DateOnly EffectiveDate => CardId is null ? SettledOn ?? Date : PaymentDate;

    public decimal SignedAmount => Type == TransactionType.Income ? Amount : -Amount;

    /// <summary>Compras no cartão são alteradas pela fatura, não pela lista de lançamentos.</summary>
    public bool IsReadOnly => CardId is not null;

    public bool IsRecurring => RecurrenceId is not null;

    /// <summary>Torna este lançamento o primeiro de uma série mensal.</summary>
    public void StartSeries(DateOnly? end)
    {
        if (CardId is not null) throw new DomainException("Compras no cartão não podem ser recorrentes.");
        if (end is { } e && e < Date) throw new DomainException("A data limite da recorrência deve ser posterior à data do lançamento.");
        RecurrenceId = Id;
        RecurrenceEnd = end;
    }

    public void JoinSeries(Guid recurrenceId, DateOnly? end)
    {
        RecurrenceId = recurrenceId;
        RecurrenceEnd = end;
    }

    /// <summary>Pula/cancela uma ocorrência pendente (sem apagá-la, para a série não recriá-la).</summary>
    public void Skip()
    {
        EnsureEditable();
        if (Status != TransactionStatus.Pending) throw new DomainException("Só lançamentos pendentes podem ser pulados.");
        IsSkipped = true;
    }

    /// <summary>Cancela uma ocorrência de série, paga ou não: some das listas e a série não a recria.</summary>
    public void CancelOccurrence()
    {
        EnsureEditable();
        if (!IsRecurring) throw new DomainException("O lançamento não é recorrente.");
        IsSkipped = true;
    }

    /// <summary>"Esta e as próximas": aplica o que é comum à série (data e situação não mudam).</summary>
    public void ApplyToSeries(TransactionType type, string? description, decimal amount, Guid? categoryId, Guid? subcategoryId)
    {
        if (!IsRecurring) throw new DomainException("O lançamento não é recorrente.");
        var valid = Create(UserId, type, description, amount, Date, null, Status, null, null, null, CreatedAt, categoryId, subcategoryId);
        Type = valid.Type;
        Description = valid.Description;
        Amount = valid.Amount;
        CategoryId = categoryId;
        SubcategoryId = subcategoryId;
    }

    /// <summary>Nova ocorrência da série, pendente, com os mesmos dados.</summary>
    public Transaction NextOccurrence(DateOnly date, DateTime now)
    {
        var next = Create(UserId, Type, Description, Amount, date, null, TransactionStatus.Pending, null, null, null, now, CategoryId, SubcategoryId);
        next.JoinSeries(RecurrenceId!.Value, RecurrenceEnd);
        return next;
    }

    /// <summary>Edita um lançamento avulso ou uma parcela (como no original, só este item muda).</summary>
    /// <param name="settledOn">Novo dia do pagamento; omitido, mantém o que já existe. Voltar a pendente apaga o dia.</param>
    public void Update(TransactionType type, string? description, decimal amount, DateOnly date,
        TransactionStatus status, Guid? categoryId, Guid? subcategoryId, DateOnly? settledOn = null)
    {
        EnsureEditable();
        var valid = Create(UserId, type, description, amount, date, null, status, null, null, null, CreatedAt, categoryId, subcategoryId);
        Type = valid.Type;
        Description = valid.Description;
        Amount = valid.Amount;
        Date = date;
        PaymentDate = date;
        Status = status;
        if (status == TransactionStatus.Pending) SettledOn = null;   // reaberto: volta a valer a data programada
        else if (settledOn is { } day) SettledOn = day;
        CategoryId = categoryId;
        SubcategoryId = subcategoryId;
    }

    /// <summary>Baixa: marca como pago ou recebido. Se o valor real for outro, o programado fica guardado.</summary>
    public void MarkPaid(decimal? actualAmount = null, DateOnly? settledOn = null)
    {
        EnsureEditable();
        if (actualAmount is { } paid && Status == TransactionStatus.Pending)
        {
            if (paid <= 0 || paid > 1_000_000_000m) throw new DomainException("O valor pago deve ser maior que zero.");
            paid = decimal.Round(paid, 2);
            if (paid != Amount)
            {
                PlannedAmount = Amount;
                Amount = paid;
            }
        }
        if (Status == TransactionStatus.Pending && settledOn is { } day) SettledOn = day;
        Status = TransactionStatus.Paid;
    }

    /// <summary>
    /// Baixa parcial: este lançamento passa a valer só o que foi pago (e fica pago) e o restante nasce como um novo
    /// lançamento pendente, avulso, na mesma data, categoria e descrição. O total do mês não muda.
    /// </summary>
    public Transaction PayPartially(decimal paid, DateTime now, DateOnly? settledOn = null)
    {
        EnsureEditable();
        if (Status != TransactionStatus.Pending) throw new DomainException("Só lançamentos pendentes podem ser pagos parcialmente.");
        if (GoalId is not null) throw new DomainException("Saídas de objetivo não podem ser divididas; informe o valor total.");
        paid = decimal.Round(paid, 2);
        if (paid <= 0 || paid >= Amount) throw new DomainException("O valor parcial deve ser maior que zero e menor que o programado.");

        var remainder = Create(UserId, Type, Description, Amount - paid, Date, null, TransactionStatus.Pending,
            null, null, null, now, CategoryId, SubcategoryId);
        Amount = paid;
        PlannedAmount = null;
        Status = TransactionStatus.Paid;
        SettledOn = settledOn;
        return remainder;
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

    /// <summary>Saída pendente de uma arrecadação de objetivo.</summary>
    public static Transaction ForGoal(Guid userId, Guid goalId, string goalName, decimal amount, DateOnly date, Guid? categoryId, DateTime now)
    {
        var label = $"Objetivo: {goalName}";
        var tx = Create(userId, TransactionType.Expense, label.Length > 200 ? label[..200] : label, amount, date, null,
            TransactionStatus.Pending, null, null, null, now, categoryId, null);
        tx.GoalId = goalId;
        return tx;
    }

    /// <summary>Ocorrência pendente de uma série importada do sistema antigo (o id antigo vira o id novo).</summary>
    public static Transaction ImportPlanned(Guid id, Guid recurrenceId, DateOnly? recurrenceEnd, Guid userId, TransactionType type,
        string description, decimal amount, DateOnly date, Guid? categoryId, DateTime now)
    {
        var tx = Create(userId, type, description, amount, date, null, TransactionStatus.Pending, null, null, null, now, categoryId, null);
        tx.Id = id;
        tx.JoinSeries(recurrenceId, recurrenceEnd);
        return tx;
    }
}
