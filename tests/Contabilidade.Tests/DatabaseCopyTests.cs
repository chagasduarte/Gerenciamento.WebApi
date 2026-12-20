using Contabilidade.Application.Budgets;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Users;
using Contabilidade.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Tests;

/// <summary>Cópia SQLite → MySQL. Só roda com TEST_MYSQL definido (precisa de um MySQL de verdade como destino).</summary>
public class DatabaseCopyTests
{
    private static async Task<Guid> PopulateAsync(TestDb t)
    {
        var u = await t.AddRegisteredUserAsync();
        u.LinkLogin(ExternalLogin.Create("google", "g-123"));
        await t.Users.SaveChangesAsync(default);

        var cats = await t.Categories.ListVisibleAsync(u.Id, default);
        var food = cats.Single(c => c.Name == "Alimentação");
        var mine = await new CreateCategory(t.Categories, t.Users, t.Clock)
            .ExecuteAsync(u.Id, new SaveCategoryCommand("Cuidados Pessoais", "expense", null, null), default);

        await new CreateBudget(t.Budgets, t.Categories, t.Users, t.Clock).ExecuteAsync(u.Id, new(food.Id, null, 500m, 2026, 12), default);
        await new CreateTemplateItem(t.BudgetTemplate, t.Categories, t.Users, t.Clock).ExecuteAsync(u.Id, new(food.Id, null, 450m), default);
        await new CreateTransaction(t.Transactions, t.Categories, t.Cards, t.Users, t.Clock).ExecuteAsync(u.Id,
            new("expense", "Mercado", 123.45m, new DateOnly(2026, 12, 10), "paid", food.Id, null, null, null, null), default);
        _ = mine;
        return u.Id;
    }

    [Fact]
    public async Task Copia_todos_os_dados_do_sqlite_para_o_mysql_sem_duplicar_o_que_a_migracao_semeou()
    {
        if (TestDb.MySqlServer is null) return;
        using var src = new TestDb(forceSqlite: true);
        using var dst = new TestDb();
        var userId = await PopulateAsync(src);

        var report = await DatabaseCopier.CopyAsync(src.Db, dst.Db, dryRun: false);

        Assert.True(report.Ok, string.Join("\n", report.Lines));
        dst.Db.ChangeTracker.Clear();
        var user = await dst.Users.GetByIdAsync(userId, default);
        Assert.NotNull(user);
        Assert.True(user!.IsRegistered);
        // Login vinculado (coleção "owned") e login original chegam ao MySQL.
        Assert.NotNull(await dst.Users.GetByExternalLoginAsync(ExternalLogin.Create("google", "g-123"), default));
        Assert.NotNull(await dst.Users.GetByExternalLoginAsync(user.Login, default));
        Assert.Equal(10, await dst.Db.Categories.CountAsync(c => c.UserId == null)); // semeadas: não duplicam
        Assert.Equal(1, await dst.Db.Categories.CountAsync(c => c.UserId == userId));
        var tx = await dst.Db.Transactions.SingleAsync();
        Assert.Equal((123.45m, new DateOnly(2026, 12, 10)), (tx.Amount, tx.Date));
        Assert.Equal(500m, (await new GetBudgetSummary(dst.Budgets, dst.Transactions, dst.Categories, dst.Users)
            .ExecuteAsync(userId, 2026, 12, "expense", default)).Totals.Planned);
    }

    [Fact]
    public async Task Ensaio_nao_grava_nada_no_destino()
    {
        if (TestDb.MySqlServer is null) return;
        using var src = new TestDb(forceSqlite: true);
        using var dst = new TestDb();
        await PopulateAsync(src);

        var report = await DatabaseCopier.CopyAsync(src.Db, dst.Db, dryRun: true);

        Assert.True(report.Ok);
        dst.Db.ChangeTracker.Clear();
        Assert.Equal(0, await dst.Db.Users.CountAsync());
        Assert.Equal(0, await dst.Db.Transactions.CountAsync());
    }
}
