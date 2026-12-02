using Microsoft.EntityFrameworkCore;
using TransactionalIntegrity.Models;

namespace TransactionalIntegrity.Data;

/// <summary>
/// Контекст базы данных Entity Framework Core для Лекции №10 (MVCC, физическая структура страниц и блокировки).
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletAuditLog> WalletAuditLogs => Set<WalletAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Настраиваем связь Один-ко-Многим (Wallets 1 -> N WalletAuditLogs) через внешний ключ WalletId
        modelBuilder.Entity<WalletAuditLog>()
            .HasOne(log => log.Wallet)
            .WithMany(w => w.AuditLogs)
            .HasForeignKey(log => log.WalletId)
            .OnDelete(DeleteBehavior.Cascade);

        // Стартовые кошельки для опытов с MVCC, блокировками и Deadlock
        modelBuilder.Entity<Wallet>().HasData(
            new Wallet { Id = 1, OwnerName = "Alice", Balance = 1000m, IsVip = true },
            new Wallet { Id = 2, OwnerName = "Bob", Balance = 500m, IsVip = false },
            new Wallet { Id = 3, OwnerName = "Charlie_Corp", Balance = 50000m, IsVip = true },
            new Wallet { Id = 4, OwnerName = "Diana_Saver", Balance = 3200m, IsVip = false },
            new Wallet { Id = 5, OwnerName = "Evan_Trader", Balance = 12500m, IsVip = false }
        );

        // Стартовые записи в журнале аудита ИБ
        modelBuilder.Entity<WalletAuditLog>().HasData(
            new WalletAuditLog
            {
                Id = 1,
                WalletId = 1,
                EventDescription = "Успешная аутентификация Alice (MFA подтверждён)",
                CreatedAtUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc)
            },
            new WalletAuditLog
            {
                Id = 2,
                WalletId = 2,
                EventDescription = "Успешная аутентификация Bob",
                CreatedAtUtc = new DateTime(2026, 12, 1, 10, 5, 0, DateTimeKind.Utc)
            }
        );
    }
}
