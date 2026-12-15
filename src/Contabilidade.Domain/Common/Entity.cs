namespace Contabilidade.Domain.Common;

public abstract class Entity<TId> where TId : notnull
{
    public TId Id { get; protected set; } = default!;
}

public interface IAggregateRoot;

public class DomainException(string message) : Exception(message);

/// <summary>Regra de negócio violada por conflito com algo que já existe (HTTP 409).</summary>
public sealed class AlreadyExistsException(string message) : DomainException(message);

/// <summary>O item existe, mas o usuário não pode alterá-lo (HTTP 403).</summary>
public sealed class ForbiddenException(string message) : DomainException(message);

/// <summary>O item não existe ou não pertence ao usuário (HTTP 404).</summary>
public sealed class NotFoundException(string message) : DomainException(message);
