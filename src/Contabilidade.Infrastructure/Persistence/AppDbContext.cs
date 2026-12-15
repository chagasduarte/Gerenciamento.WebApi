using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Budgets;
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

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Card>(e =>
        {
            e.ToTable("cards");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.Property(x => x.Limit).HasPrecision(12, 2);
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
            e.Ignore(x => x.EffectiveDate);
            e.Ignore(x => x.SignedAmount);
            e.HasIndex(x => new { x.UserId, x.Date });
            e.HasIndex(x => new { x.UserId, x.LegacyId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Card>().WithMany().HasForeignKey(x => x.CardId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Subcategory>().WithMany().HasForeignKey(x => x.SubcategoryId).OnDelete(DeleteBehavior.SetNull);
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
        });
    }
}
