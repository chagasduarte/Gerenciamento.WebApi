using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Contabilidade.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Contabilidade.Infrastructure.Auth;

public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _o = options.Value;

    public AccessToken Issue(Guid userId, string email, string name)
    {
        var expires = clock.UtcNow.AddMinutes(_o.ExpiresMinutes);
        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.Key)), SecurityAlgorithms.HmacSha256);

        var jwt = new JwtSecurityToken(
            _o.Issuer, _o.Audience,
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, email),
                new Claim("name", name)
            ],
            notBefore: clock.UtcNow, expires: expires, signingCredentials: creds);

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
