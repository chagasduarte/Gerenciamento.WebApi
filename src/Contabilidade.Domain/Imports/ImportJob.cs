using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Imports;

public enum ImportJobStatus { Queued, Processing, Completed, Failed }

/// <summary>
/// Uma importação de extrato confirmada pelo usuário. Nasce "na fila" e é concluída por quem consome a fila.
/// Serve de recibo (o usuário acompanha o andamento) e de trava de idempotência: se a mensagem for entregue
/// duas vezes, uma importação já concluída não grava de novo.
/// </summary>
public sealed class ImportJob : Entity<Guid>, IAggregateRoot
{
    public Guid UserId { get; private set; }
    public int Total { get; private set; }
    public int Processed { get; private set; }
    public ImportJobStatus Status { get; private set; }
    public string? Error { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private ImportJob() { }

    public static ImportJob Create(Guid userId, int total, DateTime now)
    {
        if (total <= 0) throw new DomainException("Nenhum lançamento para importar.");
        return new ImportJob { Id = Guid.NewGuid(), UserId = userId, Total = total, Status = ImportJobStatus.Queued, CreatedAt = now, UpdatedAt = now };
    }

    /// <summary>Concluída ou falha definitiva: não há mais nada a fazer com ela.</summary>
    public bool IsFinished => Status is ImportJobStatus.Completed or ImportJobStatus.Failed;

    public void Start(DateTime now) { if (!IsFinished) { Status = ImportJobStatus.Processing; UpdatedAt = now; } }

    public void Complete(int created, DateTime now)
    {
        Processed = created;
        Status = ImportJobStatus.Completed;
        Error = null;
        UpdatedAt = now;
    }

    public void Fail(string error, DateTime now)
    {
        Status = ImportJobStatus.Failed;
        Error = error.Length > 300 ? error[..300] : error;
        UpdatedAt = now;
    }
}

public interface IImportJobRepository
{
    Task AddAsync(ImportJob job, CancellationToken ct);
    /// <summary>Importação do usuário (consulta de andamento).</summary>
    Task<ImportJob?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    /// <summary>Importação pelo id, rastreada para alteração (uso do consumidor da fila).</summary>
    Task<ImportJob?> GetForProcessingAsync(Guid id, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
