using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Users;

public sealed class User : Entity<Guid>, IAggregateRoot
{
    public Email Email { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public string? PictureUrl { get; private set; }
    public ExternalLogin Login { get; private set; } = default!;
    public DateTime CreatedAt { get; private set; }
    public DateTime LastLoginAt { get; private set; }

    private User() { }

    public static User RegisterFromExternalLogin(
        ExternalLogin login, Email email, string name, string? pictureUrl, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(name))
            name = email.Value;

        return new User
        {
            Id = Guid.NewGuid(),
            Login = login,
            Email = email,
            Name = name.Trim(),
            PictureUrl = pictureUrl,
            CreatedAt = now,
            LastLoginAt = now
        };
    }

    public void RegisterLogin(Email email, string name, string? pictureUrl, DateTime now)
    {
        Email = email;
        if (!string.IsNullOrWhiteSpace(name)) Name = name.Trim();
        PictureUrl = pictureUrl;
        LastLoginAt = now;
    }
}
