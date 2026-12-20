using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Users;
using Contabilidade.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Tests;

/// <summary>
/// Banco dos testes. Por padrão SQLite em memória (rápido, esquema criado do modelo). Com a variável TEST_MYSQL
/// (ex.: "Server=localhost;Port=33306;User=root;Password=...") cada teste usa um banco MySQL novo com as migrações reais.
/// </summary>
public sealed class TestDb : IDisposable
{
    public static string? MySqlServer => Environment.GetEnvironmentVariable("TEST_MYSQL") is { Length: > 0 } v ? v : null;

    private readonly SqliteConnection? _conn;
    private readonly bool _mysql;
    public AppDbContext Db { get; }
    public UserRepository Users { get; }
    public CardRepository Cards { get; }
    public CategoryRepository Categories { get; }
    public BudgetRepository Budgets { get; }
    public BudgetTemplateRepository BudgetTemplate { get; }
    public LoanRepository Loans { get; }
    public GoalRepository Goals { get; }
    public AccountRepository Accounts { get; }
    public InvestmentRepository Investments { get; }
    public ImportJobRepository ImportJobs { get; }
    public TransactionRepository Transactions { get; }
    public FixedClock Clock { get; } = new();

    public TestDb(bool forceSqlite = false)
    {
        if (MySqlServer is { } server && !forceSqlite)
        {
            _mysql = true;
            Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL($"{server};Database=t_{Guid.NewGuid():N}").Options);
            Db.Database.Migrate();
        }
        else
        {
            _conn = new SqliteConnection("DataSource=:memory:");
            _conn.Open();
            Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
            Db.Database.EnsureCreated();
        }
        Users = new UserRepository(Db);
        Cards = new CardRepository(Db);
        Categories = new CategoryRepository(Db);
        Budgets = new BudgetRepository(Db);
        BudgetTemplate = new BudgetTemplateRepository(Db);
        Loans = new LoanRepository(Db);
        Goals = new GoalRepository(Db);
        Accounts = new AccountRepository(Db);
        Investments = new InvestmentRepository(Db);
        ImportJobs = new ImportJobRepository(Db);
        Transactions = new TransactionRepository(Db);
    }

    public async Task<User> AddRegisteredUserAsync(string email = "chagas@example.com", string cpf = "529.982.247-25")
    {
        var user = User.RegisterFromExternalLogin(
            ExternalLogin.Create("github", Guid.NewGuid().ToString()), Email.Create(email), "Chagas", null, Clock.UtcNow);
        user.CompleteRegistration("Chagas Duarte", Email.Create(email), Cpf.Create(cpf), true, Clock.UtcNow);
        await Users.AddAsync(user, default);
        await Users.SaveChangesAsync(default);
        return user;
    }

    public void Dispose()
    {
        if (_mysql) Db.Database.EnsureDeleted();
        Db.Dispose();
        _conn?.Dispose();
    }
}

public sealed class FixedClock : IClock
{
    public DateTime UtcNow { get; } = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
}
