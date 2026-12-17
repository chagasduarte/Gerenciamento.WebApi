using Contabilidade.Application.Auth;
using Contabilidade.Domain.Common;

namespace Contabilidade.Tests;

public class ProfileTests
{
    [Fact]
    public async Task Atualiza_nome_e_email()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();

        var dto = await new UpdateProfile(t.Users).ExecuteAsync(u.Id, new("  Novo Nome ", "NOVO@Example.com"), default);

        Assert.Equal("Novo Nome", dto.Name);
        Assert.Equal("novo@example.com", dto.Email);
        Assert.Equal("novo@example.com", (await t.Users.GetByIdAsync(u.Id, default))!.Email.Value);
    }

    [Fact]
    public async Task Email_de_outra_conta_da_conflito_mas_o_proprio_pode_repetir()
    {
        using var t = new TestDb();
        var a = await t.AddRegisteredUserAsync("a@example.com", "529.982.247-25");
        await t.AddRegisteredUserAsync("b@example.com", "111.444.777-35");
        var uc = new UpdateProfile(t.Users);

        await Assert.ThrowsAsync<ConflictException>(() => uc.ExecuteAsync(a.Id, new("Chagas", "b@example.com"), default));
        var ok = await uc.ExecuteAsync(a.Id, new("Chagas Silva", "a@example.com"), default);
        Assert.Equal("Chagas Silva", ok.Name);
    }

    [Fact]
    public async Task Rejeita_nome_curto_e_email_invalido()
    {
        using var t = new TestDb();
        var u = await t.AddRegisteredUserAsync();
        var uc = new UpdateProfile(t.Users);

        await Assert.ThrowsAsync<DomainException>(() => uc.ExecuteAsync(u.Id, new("A", "a@example.com"), default));
        await Assert.ThrowsAsync<DomainException>(() => uc.ExecuteAsync(u.Id, new("Nome Ok", "sem-arroba"), default));
    }
}
