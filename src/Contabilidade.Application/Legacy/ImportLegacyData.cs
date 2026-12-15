using System.Text.Json.Serialization;
using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Cards;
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
    [property: JsonPropertyName("parcela_total")] int? ParcelaTotal);

public sealed record LegacyExport(
    [property: JsonPropertyName("user")] LegacyUser User,
    [property: JsonPropertyName("cards")] List<LegacyCard> Cards,
    [property: JsonPropertyName("transactions")] List<LegacyTransaction> Transactions);

public sealed record ImportSummary(int CardsCreated, int CardsLinked, int TransactionsImported, int TransactionsSkipped);

/// <summary>
/// Vincula os dados do usuário do sistema antigo ao usuário novo (casado por e-mail) e importa cartões e
/// lançamentos. Idempotente: pode rodar de novo sem duplicar (usa o id antigo como chave).
/// </summary>
public sealed class ImportLegacyData(
    IUserRepository users, ICardRepository cards, ITransactionRepository transactions, IClock clock)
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

        // Lançamentos.
        var known = await transactions.LegacyIdsAsync(user.Id, ct);
        var toAdd = new List<Transaction>();
        var skipped = 0;
        foreach (var lt in data.Transactions)
        {
            if (known.Contains(lt.Id)) { skipped++; continue; }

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

            toAdd.Add(Transaction.Create(user.Id, type, lt.Descricao, lt.Valor, lt.Data, lt.Pagamento,
                status, cardId, installment, lt.Id, now));
        }

        await transactions.AddRangeAsync(toAdd, ct);
        await transactions.SaveChangesAsync(ct); // um único commit: tudo ou nada
        return new ImportSummary(created, linked, toAdd.Count, skipped);
    }
}
