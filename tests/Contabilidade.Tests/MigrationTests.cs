using Contabilidade.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Contabilidade.Tests;

public class MigrationTests
{
    [Fact]
    public async Task Migracao_de_categorias_preserva_usuario_cartao_e_lancamentos_ja_existentes()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);

        // Banco como está em produção hoje: até a migração AddTransactions, já com dados.
        await db.GetService<IMigrator>().MigrateAsync("20261215024521_AddTransactions");
        var user = Guid.NewGuid();
        var card = Guid.NewGuid();
        var tx = Guid.NewGuid();
        Exec(conn, $"""
            INSERT INTO users (Id, Name, CreatedAt, LastLoginAt, email, login_provider, login_subject, cpf)
              VALUES ('{user}', 'Chagas', '2026-12-01', '2026-12-01', 'c@example.com', 'github', '1', '52998224725');
            INSERT INTO cards (Id, UserId, Name, "Limit", InvoiceDay, DueDay, CreatedAt, LegacyId)
              VALUES ('{card}', '{user}', 'Inter', '5645.00', 1, 7, '2026-12-01', 1);
            INSERT INTO transactions (Id, UserId, Type, Description, Amount, Date, PaymentDate, Status, CardId, LegacyId, CreatedAt)
              VALUES ('{tx}', '{user}', 'Expense', 'MacBook', '329.57', '2026-12-01', '2026-12-07', 'Pending', '{card}', 77, '2026-12-01');
            """);

        await db.Database.MigrateAsync(); // aplica AddCategories

        Assert.Equal(1L, Scalar(conn, $"SELECT COUNT(*) FROM users WHERE Id = '{user}'"));
        Assert.Equal(1L, Scalar(conn, $"SELECT COUNT(*) FROM cards WHERE Id = '{card}'"));
        Assert.Equal(1L, Scalar(conn, $"SELECT COUNT(*) FROM transactions WHERE Id = '{tx}' AND CardId = '{card}' AND LegacyId = 77 AND Amount = '329.57'"));
        Assert.Equal(1L, Scalar(conn, $"SELECT COUNT(*) FROM transactions WHERE Id = '{tx}' AND CategoryId IS NULL AND SubcategoryId IS NULL"));
        Assert.Equal(10L, Scalar(conn, "SELECT COUNT(*) FROM categories WHERE UserId IS NULL"));
        Assert.Equal(14L, Scalar(conn, "SELECT COUNT(*) FROM subcategories WHERE UserId IS NULL"));
        Assert.Equal(0L, Scalar(conn, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    private static void Exec(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
    private static long Scalar(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; return Convert.ToInt64(cmd.ExecuteScalar()); }
}
