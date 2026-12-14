namespace Contabilidade.Domain.Common;

public abstract class Entity<TId> where TId : notnull
{
    public TId Id { get; protected set; } = default!;
}

public interface IAggregateRoot;

public class DomainException(string message) : Exception(message);
