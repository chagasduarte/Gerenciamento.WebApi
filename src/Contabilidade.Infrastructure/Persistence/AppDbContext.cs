using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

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
