using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TransactionalIntegrity.Data;

namespace TransactionalIntegrity.Controllers;

/// <summary>
/// Контроллер управления учебным стендом Лекции №10 (просмотр таблиц, системных полей и полный сброс БД).
/// </summary>
[ApiController]
[Route("api/stand")]
public class StandController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly string _connectionString;

    public StandController(AppDbContext db, IConfiguration configuration)
    {
        _db = db;
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    /// <summary>
    /// Показать текущее состояние кошельков (вместе со скрытыми колонками ctid, xmin, xmax) и журнал аудита ИБ.
    /// </summary>
    [HttpGet("state")]
    public async Task<IActionResult> GetState()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var wallets = await conn.QueryAsync("""
            SELECT
                ctid::text AS "PhysicalAddressCtid",
                xmin::text AS "CreatedByXmin",
                xmax::text AS "DeletedOrLockedByXmax",
                "Id",
                "OwnerName",
                "Balance",
                "IsVip"
            FROM "Wallets"
            ORDER BY "Id";
            """);

        var auditLogs = await _db.WalletAuditLogs
            .AsNoTracking()
            .OrderByDescending(l => l.Id)
            .Take(10)
            .ToListAsync();

        return Ok(new
        {
            Message = "Текущее состояние таблиц PostgreSQL 17 (с системными полями MVCC)",
            Wallets = wallets,
            RecentAuditLogs = auditLogs
        });
    }

    /// <summary>
    /// Сбросить базу данных к эталонному состоянию (чистая нулевая страница 8 КБ: ячейки (0,1)..(0,5) и xmax = 0).
    /// </summary>
    [HttpPost("reset")]
    public async Task<IActionResult> ResetState()
    {
        // TRUNCATE мгновенно пересоздаёт пустой файл страницы 0, чтобы Alice всегда начинала ровно с ячейки ctid = (0,1) и xmax = 0!
        await _db.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE "WalletAuditLogs", "Wallets" RESTART IDENTITY CASCADE;

            INSERT INTO "Wallets" ("Id", "OwnerName", "Balance", "IsVip") VALUES
                (1, 'Alice', 1000.0, true),
                (2, 'Bob', 500.0, false),
                (3, 'Charlie_Corp', 50000.0, true),
                (4, 'Diana_Saver', 3200.0, false),
                (5, 'Evan_Trader', 12500.0, false);

            INSERT INTO "WalletAuditLogs" ("Id", "WalletId", "EventDescription", "CreatedAtUtc") VALUES
                (1, 1, 'Успешная аутентификация Alice (MFA подтверждён)', '2026-12-01T10:00:00Z'),
                (2, 2, 'Успешная аутентификация Bob', '2026-12-01T10:05:00Z');

            SELECT setval(pg_get_serial_sequence('"Wallets"', 'Id'), 5, true);
            SELECT setval(pg_get_serial_sequence('"WalletAuditLogs"', 'Id'), 2, true);
            """);

        return Ok(new
        {
            Message = "Стенд успешно сброшен! Нулевая страница 8 КБ чиста: ячейки (0,1)..(0,5) со статусом xmax = 0.",
            WalletsRestored = "Alice (1000$), Bob (500$), Charlie_Corp (50000$), Diana_Saver (3200$), Evan_Trader (12500$)",
            AuditLogsCount = 2
        });
    }
}
