using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Imports;
using Contabilidade.Domain.Investments;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Subcategory> Subcategories => Set<Subcategory>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<BudgetTemplateItem> BudgetTemplateItems => Set<BudgetTemplateItem>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Investment> Investments => Set<Investment>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    // O provedor MySQL devolve DateTime nas colunas `date`, e o EF não converte isso para DateOnly sozinho.
    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<DateOnly>().HaveConversion<DateOnlyConverter>().HaveColumnType("date");

    private sealed class DateOnlyConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateOnly, DateTime>(
        d => d.ToDateTime(TimeOnly.MinValue), d => DateOnly.FromDateTime(d));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Card>(e =>
        {
            e.ToTable("cards");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.Property(x => x.Limit).HasPrecision(12, 2);
            e.Property(x => x.Brand).HasMaxLength(30);
            e.Property(x => x.Color).HasMaxLength(7);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Category>(e =>
        {
            e.ToTable("categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Color).HasMaxLength(7).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(40).IsRequired();
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(12);
            e.Ignore(x => x.IsSystem);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.Name, x.Type }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // Categorias padrão do sistema (sem dono), as mesmas do sistema antigo.
            e.HasData(SystemCatalog.Categories.Select(c => new
            {
                Id = SystemCatalog.CategoryId(c.LegacyId),
                UserId = (Guid?)null,
                c.Name,
                c.Type,
                Color = SystemCatalog.Color,
                c.Icon,
                Priority = c.Priority,
                LegacyId = (int?)c.LegacyId,
                CreatedAt = SystemCatalog.SeededAt
            }));
        });
        b.Entity<Subcategory>(e =>
        {
            e.ToTable("subcategories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.Property(x => x.Color).HasMaxLength(7).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(40).IsRequired();
            e.Ignore(x => x.IsSystem);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.CategoryId, x.Name }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasData(SystemCatalog.Subcategories.Select(s => new
            {
                Id = SystemCatalog.SubcategoryId(s.LegacyId),
                CategoryId = SystemCatalog.CategoryId(s.CategoryLegacyId),
                UserId = (Guid?)null,
                s.Name,
                Color = SystemCatalog.Color,
                s.Icon,
                LegacyId = (int?)s.LegacyId,
                CreatedAt = SystemCatalog.SeededAt
            }));
        });
        b.Entity<Transaction>(e =>
        {
            e.ToTable("transactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Description).HasMaxLength(200).IsRequired();
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.Property(x => x.PlannedAmount).HasPrecision(14, 2);
            e.Ignore(x => x.EffectiveDate);
            e.Ignore(x => x.SignedAmount);
            e.HasIndex(x => new { x.UserId, x.Date });
            e.HasIndex(x => x.RecurrenceId);
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.GoalId);
            e.HasOne<Goal>().WithMany().HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Card>().WithMany().HasForeignKey(x => x.CardId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Subcategory>().WithMany().HasForeignKey(x => x.SubcategoryId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<BudgetTemplateItem>(e =>
        {
            e.ToTable("budget_template_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Subcategory>().WithMany().HasForeignKey(x => x.SubcategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Budget>(e =>
        {
            e.ToTable("budgets");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => new { x.UserId, x.Month });
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // Apagar a categoria (ou a subcategoria) leva o orçamento dela junto.
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Subcategory>().WithMany().HasForeignKey(x => x.SubcategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Goal>(e =>
        {
            e.ToTable("goals");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(255).IsRequired();
            e.Property(x => x.Type).HasMaxLength(50).IsRequired();
            e.Property(x => x.TargetAmount).HasPrecision(14, 2);
            e.Property(x => x.MonthlyPlan).HasPrecision(14, 2);
            e.Property(x => x.SavedAmount).HasPrecision(14, 2);
            e.Property(x => x.CollectingAmount).HasPrecision(14, 2);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Account>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Balance).HasPrecision(14, 2);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Investment>(e =>
        {
            e.ToTable("investments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Institution).HasMaxLength(80);
            e.Property(x => x.InvestedAmount).HasPrecision(14, 2);
            e.Property(x => x.CurrentValue).HasPrecision(14, 2);
            e.Ignore(x => x.Profit);
            e.Ignore(x => x.ProfitPercent);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ImportJob>(e =>
        {
            e.ToTable("import_jobs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Error).HasMaxLength(300);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Loan>(e =>
        {
            e.ToTable("loans");
            e.HasKey(x => x.Id);
            // Id gerado no domínio: sem isto o EF trata filho novo de agregado rastreado como já existente.
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Institution).HasMaxLength(120).IsRequired();
            e.Property(x => x.Principal).HasPrecision(14, 2);
            e.Property(x => x.MonthlyRate).HasPrecision(8, 4);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Installments).WithOne().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.LoanId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Installments).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Navigation(x => x.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        b.Entity<LoanInstallment>(e =>
        {
            e.ToTable("loan_installments");
            e.HasKey(x => x.Id);
            // Id gerado no domínio: sem isto o EF trata filho novo de agregado rastreado como já existente.
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.OriginalAmount).HasPrecision(14, 2);
            e.Property(x => x.PrincipalComponent).HasPrecision(14, 2);
            e.Property(x => x.InterestComponent).HasPrecision(14, 2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.LoanId, x.Number }).IsUnique();
        });

        b.Entity<LoanPayment>(e =>
        {
            e.ToTable("loan_payments");
            e.HasKey(x => x.Id);
            // Id gerado no domínio: sem isto o EF trata filho novo de agregado rastreado como já existente.
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.AmountPaid).HasPrecision(14, 2);
            e.Property(x => x.DiscountAmount).HasPrecision(14, 2);
            e.Property(x => x.PenaltyInterest).HasPrecision(14, 2);
            e.Property(x => x.Method).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.InstallmentId);
        });

        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.PictureUrl).HasMaxLength(1000);
            e.Property(x => x.Cpf)
                .HasColumnName("cpf").HasMaxLength(11)
                .HasConversion(v => v!.Value, v => Cpf.Create(v));
            e.HasIndex(x => x.Cpf).IsUnique();
            e.Ignore(x => x.IsRegistered);
            e.ComplexProperty(x => x.Email, c => c.Property(p => p.Value).HasColumnName("email").HasMaxLength(254).IsRequired());
            e.ComplexProperty(x => x.Login, c =>
            {
                c.Property(p => p.Provider).HasColumnName("login_provider").HasMaxLength(50).IsRequired();
                c.Property(p => p.Subject).HasColumnName("login_subject").HasMaxLength(200).IsRequired();
            });
            e.OwnsMany(x => x.LinkedLogins, l =>
            {
                l.ToTable("user_linked_logins");
                l.WithOwner().HasForeignKey("UserId");
                l.Property<int>("Id");
                l.HasKey("Id");
                l.Property(p => p.Provider).HasMaxLength(50).IsRequired();
                l.Property(p => p.Subject).HasMaxLength(200).IsRequired();
                l.HasIndex(p => new { p.Provider, p.Subject }).IsUnique();
            });
            e.Navigation(x => x.LinkedLogins).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }
}
