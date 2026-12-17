using System.Text.Json.Serialization;
using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Legacy;

// Formato gerado por tools/legacy-export.sql (colunas do Postgres antigo).
public sealed record LegacyUser(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("nome")] string? Nome);

public sealed record LegacyCard(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("nome")] string Nome,
    [property: JsonPropertyName("limite")] decimal Limite,
    [property: JsonPropertyName("dia_fatura")] int DiaFatura,
    [property: JsonPropertyName("dia_vencimento")] int? DiaVencimento);

public sealed record LegacyCategory(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("nome")] string Nome,
    [property: JsonPropertyName("icone")] string? Icone,
    [property: JsonPropertyName("cor")] string? Cor,
    [property: JsonPropertyName("tipo")] string? Tipo,
    [property: JsonPropertyName("userid")] int? UserId);

public sealed record LegacySubcategory(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("idcategoria")] int IdCategoria,
    [property: JsonPropertyName("nome")] string Nome,
    [property: JsonPropertyName("icone")] string? Icone,
    [property: JsonPropertyName("cor")] string? Cor,
    [property: JsonPropertyName("userid")] int? UserId);

public sealed record LegacyTransaction(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("descricao")] string Descricao,
    [property: JsonPropertyName("valor")] decimal Valor,
    [property: JsonPropertyName("data")] DateOnly Data,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("cartaoid")] int? CartaoId,
    [property: JsonPropertyName("pagamento")] DateOnly? Pagamento,
    [property: JsonPropertyName("parcela_grupo_id")] Guid? ParcelaGrupoId,
    [property: JsonPropertyName("parcela_numero")] int? ParcelaNumero,
    [property: JsonPropertyName("parcela_total")] int? ParcelaTotal,
    [property: JsonPropertyName("idcategoria")] int? IdCategoria = null,
    [property: JsonPropertyName("idsubcategoria")] int? IdSubcategoria = null);

public sealed record LegacyBudget(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("categoriaid")] int CategoriaId,
    [property: JsonPropertyName("subcategoriaid")] int? SubcategoriaId,
    [property: JsonPropertyName("valor")] decimal Valor,
    [property: JsonPropertyName("tipo")] string? Tipo,
    [property: JsonPropertyName("data")] DateOnly Data);

public sealed record LegacyGoal(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("nome")] string Nome,
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("valor_objetivo")] decimal ValorObjetivo,
    [property: JsonPropertyName("valor_mensal")] decimal ValorMensal,
    [property: JsonPropertyName("valor_acumulado")] decimal ValorAcumulado,
    [property: JsonPropertyName("data_final")] DateOnly DataFinal);

public sealed record LegacyLoanInstallment(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("installment_number")] int Number,
    [property: JsonPropertyName("due_date")] string DueDate,
    [property: JsonPropertyName("original_amount")] decimal OriginalAmount,
    [property: JsonPropertyName("principal_component")] decimal PrincipalComponent,
    [property: JsonPropertyName("interest_component")] decimal InterestComponent,
    [property: JsonPropertyName("status")] string? Status);

public sealed record LegacyLoanPayment(
    [property: JsonPropertyName("installment_id")] Guid? InstallmentId,
    [property: JsonPropertyName("payment_date")] string PaymentDate,
    [property: JsonPropertyName("amount_paid")] decimal AmountPaid,
    [property: JsonPropertyName("discount_amount")] decimal DiscountAmount,
    [property: JsonPropertyName("penalty_interest")] decimal PenaltyInterest,
    [property: JsonPropertyName("payment_method")] string? PaymentMethod);

public sealed record LegacyLoan(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("institution_name")] string InstitutionName,
    [property: JsonPropertyName("principal_amount")] decimal PrincipalAmount,
    [property: JsonPropertyName("monthly_interest_rate")] decimal MonthlyInterestRate,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("contracted_at")] string ContractedAt,
    [property: JsonPropertyName("installments")] List<LegacyLoanInstallment> Installments,
    [property: JsonPropertyName("payments")] List<LegacyLoanPayment> Payments);

public sealed record LegacyPlanned(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("descricao")] string Descricao,
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("valor")] decimal Valor,
    [property: JsonPropertyName("data_prevista")] DateOnly DataPrevista,
    [property: JsonPropertyName("idcategoria")] int? IdCategoria,
    [property: JsonPropertyName("recorrencia")] string Recorrencia,
    [property: JsonPropertyName("data_limite_recorrencia")] DateOnly? DataLimite,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("parent_recurrence_id")] Guid? ParentId);

public sealed record LegacyExport(
    [property: JsonPropertyName("user")] LegacyUser User,
    [property: JsonPropertyName("cards")] List<LegacyCard> Cards,
    [property: JsonPropertyName("transactions")] List<LegacyTransaction> Transactions,
    [property: JsonPropertyName("categories")] List<LegacyCategory>? Categories = null,
    [property: JsonPropertyName("subcategories")] List<LegacySubcategory>? Subcategories = null,
    [property: JsonPropertyName("budgets")] List<LegacyBudget>? Budgets = null,
    [property: JsonPropertyName("goals")] List<LegacyGoal>? Goals = null,
    [property: JsonPropertyName("loans")] List<LegacyLoan>? Loans = null,
    [property: JsonPropertyName("planned")] List<LegacyPlanned>? Planned = null);

public sealed record ImportSummary(
    int CardsCreated, int CardsLinked, int TransactionsImported, int TransactionsSkipped,
    int CategoriesCreated = 0, int SubcategoriesCreated = 0, int TransactionsCategorized = 0, int BudgetsImported = 0, int GoalsImported = 0, int LoansImported = 0, int PlannedImported = 0);

/// <summary>
/// Vincula os dados do usuário do sistema antigo ao usuário novo (casado por e-mail) e importa cartões e
/// lançamentos. Idempotente: pode rodar de novo sem duplicar (usa o id antigo como chave).
/// </summary>
public sealed class ImportLegacyData(
    IUserRepository users, ICardRepository cards, ITransactionRepository transactions,
    ICategoryRepository categories, IBudgetRepository budgets, IGoalRepository goals, ILoanRepository loans, IClock clock)
{
    public async Task<ImportSummary> ExecuteAsync(LegacyExport data, string? emailOverride, CancellationToken ct)
    {
        var email = Email.Create(emailOverride ?? data.User.Email);
        var user = await users.GetByEmailAsync(email, ct)
            ?? throw new DomainException($"Nenhum usuário novo com o e-mail {email.Value}. Faça login e conclua o cadastro antes.");
        if (!user.IsRegistered)
            throw new DomainException("O usuário novo ainda não concluiu o cadastro.");

        var now = clock.UtcNow;

        // Cartões: reaproveita o que já existe (por id antigo ou por nome) antes de criar.
        var existing = await cards.ListByUserAsync(user.Id, ct);
        var cardIds = new Dictionary<int, Guid>();
        int created = 0, linked = 0;
        foreach (var lc in data.Cards)
        {
            var card = existing.FirstOrDefault(c => c.LegacyId == lc.Id)
                ?? existing.FirstOrDefault(c => c.LegacyId is null &&
                       string.Equals(c.Name, lc.Nome.Trim(), StringComparison.OrdinalIgnoreCase));
            if (card is null)
            {
                card = Card.Create(user.Id, lc.Nome, lc.Limite, lc.DiaFatura, lc.DiaVencimento, now);
                card.LinkLegacy(lc.Id);
                await cards.AddAsync(card, ct);
                existing.Add(card);
                created++;
            }
            else if (card.LegacyId is null)
            {
                card.LinkLegacy(lc.Id);
                linked++;
            }
            cardIds[lc.Id] = card.Id;
        }

        // Categorias e subcategorias: as padrão do sistema já existem (reconhecidas pelo id antigo); as do usuário
        // são reaproveitadas por id antigo ou por nome, e criadas se faltarem.
        var (categoryIds, categoriesCreated) = await ImportCategories(user.Id, data.Categories ?? [], now, ct);
        var (subcategoryIds, subcategoriesCreated) =
            await ImportSubcategories(user.Id, data.Subcategories ?? [], categoryIds, now, ct);

        (Guid? Category, Guid? Subcategory) CategoryOf(LegacyTransaction lt)
        {
            Guid? category = null, subcategory = null;
            if (lt.IdCategoria is { } lc)
                category = categoryIds.TryGetValue(lc, out var cid)
                    ? cid : throw new DomainException($"Lançamento {lt.Id}: categoria {lc} não encontrada na exportação.");
            if (lt.IdSubcategoria is { } ls)
                subcategory = subcategoryIds.TryGetValue(ls, out var sid)
                    ? sid : throw new DomainException($"Lançamento {lt.Id}: subcategoria {ls} não encontrada na exportação.");
            return (category, subcategory);
        }

        // Lançamentos.
        var known = await transactions.ImportedByLegacyIdAsync(user.Id, ct);
        var toAdd = new List<Transaction>();
        int skipped = 0, categorized = 0;
        foreach (var lt in data.Transactions)
        {
            if (known.TryGetValue(lt.Id, out var already))
            {
                // Já importado: só completa a categoria se ainda não tinha (importações anteriores a esta tela).
                var (cat, sub) = CategoryOf(lt);
                if (already.CategoryId is null && already.SubcategoryId is null && (cat, sub) != (null, null))
                {
                    already.SetCategory(cat, sub);
                    categorized++;
                }
                skipped++;
                continue;
            }

            var type = lt.Tipo.ToLowerInvariant() switch
            {
                "entrada" => TransactionType.Income,
                "saida" => TransactionType.Expense,
                _ => throw new DomainException($"Lançamento {lt.Id}: tipo desconhecido '{lt.Tipo}'.")
            };
            var status = lt.Status.ToLowerInvariant() == "pago" ? TransactionStatus.Paid : TransactionStatus.Pending;

            Guid? cardId = null;
            if (lt.CartaoId is { } legacyCard)
                cardId = cardIds.TryGetValue(legacyCard, out var cid)
                    ? cid
                    : throw new DomainException($"Lançamento {lt.Id}: cartão {legacyCard} não encontrado na exportação.");

            Installment? installment = lt.ParcelaGrupoId is { } g && lt.ParcelaNumero is { } n && lt.ParcelaTotal is { } t
                ? new Installment(g, n, t) : null;

            var (category, subcategory) = CategoryOf(lt);
            toAdd.Add(Transaction.Create(user.Id, type, lt.Descricao, lt.Valor, lt.Data, lt.Pagamento,
                status, cardId, installment, lt.Id, now, category, subcategory));
        }

        // Orçamentos (planejamento): só os que ainda não foram importados.
        var knownBudgets = await budgets.ImportedByLegacyIdAsync(user.Id, ct);
        var budgetsAdded = 0;
        foreach (var lb in data.Budgets ?? [])
        {
            if (knownBudgets.ContainsKey(lb.Id)) continue;
            var categoryId = categoryIds.TryGetValue(lb.CategoriaId, out var bc)
                ? bc : throw new DomainException($"Orçamento {lb.Id}: categoria {lb.CategoriaId} não encontrada na exportação.");
            Guid? subId = null;
            if (lb.SubcategoriaId is { } ls)
                subId = subcategoryIds.TryGetValue(ls, out var bs)
                    ? bs : throw new DomainException($"Orçamento {lb.Id}: subcategoria {ls} não encontrada na exportação.");
            var income = lb.Tipo?.ToLowerInvariant() is "receita" or "entrada";
            await budgets.AddAsync(Budget.Create(user.Id, categoryId, subId,
                income ? CategoryType.Income : CategoryType.Expense, lb.Valor, lb.Data, lb.Id, now), ct);
            budgetsAdded++;
        }

        // Objetivos: só os que ainda não foram importados.
        var knownGoals = await goals.ImportedByLegacyIdAsync(user.Id, ct);
        var goalsAdded = 0;
        foreach (var lg in data.Goals ?? [])
        {
            if (knownGoals.ContainsKey(lg.Id)) continue;
            await goals.AddAsync(Goal.Create(user.Id, lg.Nome, lg.Tipo, lg.ValorObjetivo, lg.ValorMensal, lg.ValorAcumulado,
                lg.DataFinal, lg.Id, now), ct);
            goalsAdded++;
        }

        // Empréstimos: contrato inteiro (parcelas e pagamentos) só se ainda não foi importado.
        var knownLoans = await loans.ImportedLegacyIdsAsync(user.Id, ct);
        var loansAdded = 0;
        foreach (var ll in data.Loans ?? [])
        {
            if (knownLoans.Contains(ll.Id)) continue;
            // O sistema antigo tratava taxa < 1 como fração (0,0185 = 1,85%) e >= 1 como percentual.
            var rate = ll.MonthlyInterestRate is > 0 and < 1 ? ll.MonthlyInterestRate * 100m : ll.MonthlyInterestRate;
            var installments = ll.Installments.Select(i => new Loan.ImportedInstallment(i.Id, i.Number, DateOnly.Parse(i.DueDate[..10]),
                i.OriginalAmount, i.PrincipalComponent, i.InterestComponent,
                string.Equals(i.Status, "PAID", StringComparison.OrdinalIgnoreCase))).ToList();
            var payments = ll.Payments.Where(p => p.InstallmentId is not null).Select(p => new Loan.ImportedPayment(p.InstallmentId!.Value,
                DateOnly.Parse(p.PaymentDate[..10]), p.AmountPaid, p.DiscountAmount, p.PenaltyInterest,
                string.IsNullOrWhiteSpace(p.PaymentMethod) ? "Não informado" : p.PaymentMethod.Trim())).ToList();
            await loans.AddAsync(Loan.Import(user.Id, ll.Id, ll.InstitutionName, ll.PrincipalAmount, rate,
                string.Equals(ll.Status, "PAID_OFF", StringComparison.OrdinalIgnoreCase),
                DateOnly.Parse(ll.ContractedAt[..10]), installments, payments, now), ct);
            loansAdded++;
        }

        // Lançamentos planejados recorrentes (mensais): só as ocorrências ainda em aberto; as liquidadas já são lançamentos.
        var knownSeries = (await transactions.ListRecurringAsync(user.Id, ct)).Select(t => t.Id).ToHashSet();
        var plannedAdded = new List<Transaction>();
        foreach (var lp in data.Planned ?? [])
        {
            if (!string.Equals(lp.Recorrencia, "MENSAL", StringComparison.OrdinalIgnoreCase)) continue;
            var open = lp.Status.ToUpperInvariant() is "PENDING" or "SKIPPED" or "CANCELLED";
            if (!open || knownSeries.Contains(lp.Id)) continue;
            var type = lp.Tipo.ToUpperInvariant() switch
            {
                "RECEITA" => TransactionType.Income,
                "DESPESA" => TransactionType.Expense,
                _ => throw new DomainException($"Planejado {lp.Id}: tipo desconhecido '{lp.Tipo}'.")
            };
            Guid? categoryId = null;
            if (lp.IdCategoria is { } lc)
                categoryId = categoryIds.TryGetValue(lc, out var pc)
                    ? pc : throw new DomainException($"Planejado {lp.Id}: categoria {lc} não encontrada na exportação.");
            var tx = Transaction.ImportPlanned(lp.Id, lp.ParentId ?? lp.Id, lp.DataLimite, user.Id, type, lp.Descricao, lp.Valor, lp.DataPrevista,
                categoryId, now);
            if (!lp.Status.Equals("PENDING", StringComparison.OrdinalIgnoreCase)) tx.CancelOccurrence();
            plannedAdded.Add(tx);
        }

        await transactions.AddRangeAsync(toAdd.Concat(plannedAdded).ToList(), ct);
        await transactions.SaveChangesAsync(ct); // um único commit: tudo ou nada
        return new ImportSummary(created, linked, toAdd.Count, skipped,
            categoriesCreated, subcategoriesCreated, categorized + toAdd.Count(t => t.CategoryId is not null), budgetsAdded, goalsAdded, loansAdded, plannedAdded.Count);
    }

    private async Task<(Dictionary<int, Guid> Ids, int Created)> ImportCategories(
        Guid userId, List<LegacyCategory> legacy, DateTime now, CancellationToken ct)
    {
        var existing = await categories.ListVisibleAsync(userId, ct);
        var ids = new Dictionary<int, Guid>();
        var created = 0;
        foreach (var lc in legacy)
        {
            var type = string.Equals(lc.Tipo, "receita", StringComparison.OrdinalIgnoreCase)
                ? CategoryType.Income : CategoryType.Expense;
            var category = existing.FirstOrDefault(c => c.LegacyId == lc.Id)
                ?? existing.FirstOrDefault(c => c.UserId == userId && c.LegacyId is null && c.Type == type &&
                       string.Equals(c.Name, lc.Nome.Trim(), StringComparison.OrdinalIgnoreCase));
            if (category is null)
            {
                category = Category.Create(userId, lc.Nome, type, lc.Cor, SafeIcon(lc.Icone), now);
                category.LinkLegacy(lc.Id);
                await categories.AddAsync(category, ct);
                existing.Add(category);
                created++;
            }
            else if (category.LegacyId is null)
            {
                category.LinkLegacy(lc.Id);
            }
            ids[lc.Id] = category.Id;
        }
        return (ids, created);
    }

    private async Task<(Dictionary<int, Guid> Ids, int Created)> ImportSubcategories(
        Guid userId, List<LegacySubcategory> legacy, Dictionary<int, Guid> categoryIds, DateTime now, CancellationToken ct)
    {
        var existing = await categories.ListSubcategoriesVisibleAsync(userId, ct);
        var ids = new Dictionary<int, Guid>();
        var created = 0;
        foreach (var ls in legacy)
        {
            var categoryId = categoryIds.TryGetValue(ls.IdCategoria, out var cid)
                ? cid : throw new DomainException($"Subcategoria {ls.Id}: categoria {ls.IdCategoria} não encontrada na exportação.");
            var sub = existing.FirstOrDefault(s => s.LegacyId == ls.Id)
                ?? existing.FirstOrDefault(s => s.UserId == userId && s.LegacyId is null && s.CategoryId == categoryId &&
                       string.Equals(s.Name, ls.Nome.Trim(), StringComparison.OrdinalIgnoreCase));
            if (sub is null)
            {
                sub = Subcategory.Create(categoryId, userId, ls.Nome, ls.Cor, SafeIcon(ls.Icone), now);
                sub.LinkLegacy(ls.Id);
                await categories.AddAsync(sub, ct);
                existing.Add(sub);
                created++;
            }
            else if (sub.LegacyId is null)
            {
                sub.LinkLegacy(ls.Id);
            }
            ids[ls.Id] = sub.Id;
        }
        return (ids, created);
    }

    /// <summary>O sistema antigo tem nomes de ícone inválidos (ex.: "pricetag-inline"); cai no ícone padrão.</summary>
    private static string? SafeIcon(string? icon) =>
        icon is { Length: > 0 and <= 40 } && icon.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
            ? icon : null;
}
