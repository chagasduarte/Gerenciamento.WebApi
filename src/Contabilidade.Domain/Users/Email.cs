using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Users;

public sealed record Email
{
    public string Value { get; }

    private Email(string value) => Value = value;

    public static Email Create(string? value)
    {
        var v = value?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(v) || !v.Contains('@') || v.Length > 254)
            throw new DomainException("E-mail inválido.");
        return new Email(v);
    }

    public override string ToString() => Value;
}
