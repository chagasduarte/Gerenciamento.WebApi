using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Users;

public sealed record Cpf
{
    /// <summary>Somente os 11 dígitos.</summary>
    public string Value { get; }

    private Cpf(string value) => Value = value;

    public static Cpf Create(string? input)
    {
        var d = new string((input ?? "").Where(char.IsDigit).ToArray());
        if (!IsValid(d)) throw new DomainException("CPF inválido.");
        return new Cpf(d);
    }

    private static bool IsValid(string d)
    {
        if (d.Length != 11 || d.Distinct().Count() == 1) return false;
        return Digit(d, 9) == d[9] - '0' && Digit(d, 10) == d[10] - '0';
    }

    private static int Digit(string d, int len)
    {
        var sum = 0;
        for (var i = 0; i < len; i++) sum += (d[i] - '0') * (len + 1 - i);
        var r = sum * 10 % 11;
        return r == 10 ? 0 : r;
    }

    public override string ToString() => Value;
}
