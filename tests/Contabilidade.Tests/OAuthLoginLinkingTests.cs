using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Auth;
using Contabilidade.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Tests;

public class OAuthLoginLinkingTests
{
    private sealed class FakeProvider(string name, OAuthUserInfo info) : IOAuthProvider
    {
        public string Name => name;
        public Uri BuildAuthorizationUrl(string state, string codeChallenge) => new("https://example.com");
        public Task<OAuthUserInfo> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct) => Task.FromResult(info);
    }

    private sealed class FakeFactory(params IOAuthProvider[] providers) : IOAuthProviderFactory
    {
        public IOAuthProvider? Get(string name) => providers.FirstOrDefault(p => p.Name == name);
    }

    private sealed class FakeTokens : ITokenService
    {
        public AccessToken Issue(Guid userId, string email, string name) => new("t", DateTime.UtcNow.AddHours(1));
    }

    private static CompleteOAuthLogin UseCase(TestDb t, params IOAuthProvider[] providers) =>
        new(new FakeFactory(providers), t.Users, new FakeTokens(), t.Clock);

    [Fact]
    public async Task Primeiro_login_por_outro_provedor_com_mesmo_email_vincula_a_conta_existente()
    {
        using var t = new TestDb();
        var existing = await t.AddRegisteredUserAsync("chagas@example.com");
        var google = new FakeProvider("google", new OAuthUserInfo("g-1", "Chagas@Example.com", "Chagas G", "pic"));

        var result = await UseCase(t, google).ExecuteAsync("google", "c", "v", default);

        Assert.Equal(existing.Id, result.User.Id);
        Assert.True(result.User.Registered);
        Assert.Equal(1, await t.Db.Users.CountAsync());
    }

    [Fact]
    public async Task Login_seguinte_pelo_provedor_vinculado_entra_na_mesma_conta()
    {
        using var t = new TestDb();
        var existing = await t.AddRegisteredUserAsync("chagas@example.com");
        var google = new FakeProvider("google", new OAuthUserInfo("g-1", "chagas@example.com", "Chagas", null));
        await UseCase(t, google).ExecuteAsync("google", "c", "v", default);

        // Mesmo subject, agora com outro e-mail no Google: continua a mesma conta.
        var google2 = new FakeProvider("google", new OAuthUserInfo("g-1", "outro@example.com", "Chagas", null));
        t.Db.ChangeTracker.Clear();
        var result = await UseCase(t, google2).ExecuteAsync("google", "c", "v", default);

        Assert.Equal(existing.Id, result.User.Id);
        Assert.Equal(1, await t.Db.Users.CountAsync());
    }

    [Fact]
    public async Task Email_diferente_cria_conta_nova()
    {
        using var t = new TestDb();
        var existing = await t.AddRegisteredUserAsync("chagas@example.com");
        var google = new FakeProvider("google", new OAuthUserInfo("g-2", "novo@example.com", "Novo", null));

        var result = await UseCase(t, google).ExecuteAsync("google", "c", "v", default);

        Assert.NotEqual(existing.Id, result.User.Id);
        Assert.False(result.User.Registered);
        Assert.Equal(2, await t.Db.Users.CountAsync());
    }

    [Fact]
    public async Task Provedor_original_continua_funcionando_depois_do_vinculo()
    {
        using var t = new TestDb();
        var existing = await t.AddRegisteredUserAsync("chagas@example.com");
        var google = new FakeProvider("google", new OAuthUserInfo("g-1", "chagas@example.com", "Chagas", null));
        await UseCase(t, google).ExecuteAsync("google", "c", "v", default);

        var github = new FakeProvider(existing.Login.Provider, new OAuthUserInfo(existing.Login.Subject, "chagas@example.com", "Chagas", null));
        t.Db.ChangeTracker.Clear();
        var result = await UseCase(t, github).ExecuteAsync(existing.Login.Provider, "c", "v", default);

        Assert.Equal(existing.Id, result.User.Id);
    }
}
