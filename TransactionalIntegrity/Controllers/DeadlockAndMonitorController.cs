using Dapper;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace TransactionalIntegrity.Controllers;

/// <summary>
/// Блок 3 Лекции №10: Мониторинг состояния гонки и блокировок в реальном времени через системные представления
/// `pg_locks`, `pg_stat_activity`, функцию `pg_blocking_pids()`, а также воспроизведение и предотвращение Deadlock (40P01).
/// </summary>
[ApiController]
[Route("api/monitor")]
public class DeadlockAndMonitorController : ControllerBase
{
    private readonly string _connectionString;

    public DeadlockAndMonitorController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    /// <summary>
    /// 1. Живой монитор системной таблицы `pg_locks` + `pg_stat_activity` в базе cyberbank.
    /// </summary>
    /// <remarks>
    /// Запустите любую долгую блокировку в контроллере LocksHierarchy, а в соседней вкладке вызовите этот метод!
    /// Вы увидите все удерживаемые (`granted = true`) и ожидающие (`granted = false`) замки на уровне СУБД.
    /// </remarks>
    [HttpGet("1-pg-locks-live")]
    public async Task<IActionResult> GetLivePgLocks()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var locks = await conn.QueryAsync("""
            SELECT
                l.pid AS "BackendPid",
                a.state AS "SessionState",
                a.wait_event_type AS "WaitEventType",
                a.wait_event AS "WaitEvent",
                l.locktype AS "LockType",
                COALESCE(l.relation::regclass::text, '-') AS "RelationName",
                CASE
                    WHEN l.page IS NOT NULL AND l.tuple IS NOT NULL THEN '(' || l.page || ',' || l.tuple || ')'
                    ELSE '-'
                END AS "PageAndTuple",
                COALESCE(l.transactionid::text, l.virtualxid, '-') AS "TargetXidOrVirtualXid",
                l.mode AS "LockMode",
                l.granted AS "IsGranted",
                ROUND(EXTRACT(EPOCH FROM (NOW() - a.query_start))::numeric, 2) AS "QueryAgeSeconds",
                LEFT(a.query, 160) AS "CurrentSqlQuery"
            FROM pg_locks l
            JOIN pg_stat_activity a ON a.pid = l.pid
            WHERE a.datname = current_database()
              AND l.pid <> pg_backend_pid()
            ORDER BY l.granted ASC, l.pid, l.locktype;
            """);

        var list = locks.ToList();

        return Ok(new
        {
            Legend = new
            {
                IsGranted_False = "🚨 ОЖИДАЕТ В ОЧЕРЕДИ! Транзакция заблокирована и не может идти дальше.",
                IsGranted_True = "✅ Блокировка успешно выдана и удерживается этим процессом (PID).",
                LockTypes = "relation = таблица/индекс; transactionid = ожидание завершения чужого XID; tuple = очередь на конкретную строку; virtualxid = виртуальный номер транзакции."
            },
            TotalLockEntriesOtherSessions = list.Count,
            ActiveAndWaitingLocks = list
        });
    }

    /// <summary>
    /// 2. Дерево блокировок (Кто кого держит прямо сейчас?): `pg_blocking_pids()` для расследования зависаний БД.
    /// </summary>
    [HttpGet("2-blocking-tree")]
    public async Task<IActionResult> GetBlockingTree()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var blockedChains = (await conn.QueryAsync("""
            SELECT
                blocked.pid AS "VictimPid",
                ROUND(EXTRACT(EPOCH FROM (NOW() - blocked.query_start))::numeric, 2) AS "VictimWaitingSeconds",
                blocked.wait_event_type || ':' || blocked.wait_event AS "VictimWaitReason",
                blocked.query AS "VictimBlockedSql",
                blocker.pid AS "BlockerPid",
                blocker.state AS "BlockerSessionState",
                ROUND(EXTRACT(EPOCH FROM (NOW() - blocker.xact_start))::numeric, 2) AS "BlockerTransactionAgeSeconds",
                blocker.query AS "BlockerLastSql",
                'SELECT pg_terminate_backend(' || blocker.pid || ');' AS "EmergencyKillSql"
            FROM pg_stat_activity blocked
            CROSS JOIN LATERAL unnest(pg_blocking_pids(blocked.pid)) AS blocker_pid
            JOIN pg_stat_activity blocker ON blocker.pid = blocker_pid
            WHERE blocked.datname = current_database();
            """)).ToList();

        return Ok(new
        {
            HasBlockedSessions = blockedChains.Count > 0,
            BlockedCount = blockedChains.Count,
            Message = blockedChains.Count > 0
                ? "🚨 ОБНАРУЖЕНА БЛОКИРОВКА! Ниже показано, какой процесс (BlockerPid) мешает работать жертве (VictimPid)."
                : "✅ Сейчас заблокированных (ожидающих) запросов нет. Чтобы увидеть дерево в действии: запустите в Вкладке 1 блокировку из /api/locks, во Вкладке 2 — конкурирующий запрос, а во Вкладке 3 обновите этот эндпоинт!",
            BlockingChains = blockedChains
        });
    }

    /// <summary>
    /// 3. Аварийное завершение зависшей или вредоносной транзакции по её PID (`pg_terminate_backend`).
    /// </summary>
    [HttpPost("3-kill-blocking-session")]
    public async Task<IActionResult> TerminateBackendSession([FromQuery] int targetPid)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        bool terminated = await conn.ExecuteScalarAsync<bool>("""
            SELECT pg_terminate_backend(@Pid)
            FROM pg_stat_activity
            WHERE pid = @Pid
              AND datname = current_database()
              AND pid <> pg_backend_pid();
            """, new { Pid = targetPid });

        if (!terminated)
        {
            return NotFound(new
            {
                Message = $"Сессия с PID={targetPid} в базе cyberbank не найдена (или уже завершилась)."
            });
        }

        return Ok(new
        {
            TerminatedPid = targetPid,
            Status = $"💥 Сессия PID={targetPid} принудительно уничтожена командой pg_terminate_backend! Её транзакция автоматически откатилась (ROLLBACK), а все ждавшие её запросы разблокированы!"
        });
    }

    // =========================================================================
    // ОПЫТ 4: ВЗАИМОБЛОКИРОВКА (DEADLOCK — SQLSTATE 40P01) И ЗАЩИТА УПОРЯДОЧИВАНИЕМ
    // =========================================================================

    /// <summary>
    /// 4. Классический банковский Deadlock (Alice -> Bob против Bob -> Alice) и защита через сортировку ID!
    /// </summary>
    /// <remarks>
    /// Как воспроизвести настоящий Deadlock (SQLSTATE 40P01) в 2 вкладках Swagger:
    /// 1. Вкладка 1: `fromWalletId = 1` (Alice), `toWalletId = 2` (Bob), `amount = 100`, `preventDeadlockByOrdering = false`.
    /// 2. Вкладка 2 (сразу следом!): `fromWalletId = 2` (Bob), `toWalletId = 1` (Alice), `amount = 50`, `preventDeadlockByOrdering = false`.
    /// Что произойдёт:
    /// - Вкладка 1 заблокирует кошелёк №1 и через 6 сек попросит кошелёк №2.
    /// - Вкладка 2 заблокирует кошелёк №2 и через 6 сек попросит кошелёк №1.
    /// - Возникнет замкнутый круг ожидания («смертельные объятия»). Ровно через 1 секунду (`deadlock_timeout = 1s`)
    ///   детектор взаимоблокировок PostgreSQL построит граф ожидания (Wait-For Graph), убьёт одну из транзакций с кодом `40P01`,
    ///   а вторая успешно завершит перевод!
    /// 3. А теперь поставьте в обеих вкладках `preventDeadlockByOrdering = true`:
    ///    Обе транзакции будут захватывать замки строго по возрастанию ID (сначала Id=1, затем Id=2). Deadlock исчезает навсегда!
    /// </remarks>
    [HttpPost("4-deadlock-transfer")]
    public async Task<IActionResult> TransferWithOptionalDeadlockProtection(
        [FromQuery] int fromWalletId = 1,
        [FromQuery] int toWalletId = 2,
        [FromQuery] decimal amount = 100m,
        [FromQuery] bool preventDeadlockByOrdering = false,
        [FromQuery] int delaySeconds = 6)
    {
        if (fromWalletId == toWalletId)
            return BadRequest("Счета отправителя и получателя должны отличаться.");

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        try
        {
            await using var tx = await conn.BeginTransactionAsync();

            int myPid = await conn.ExecuteScalarAsync<int>("SELECT pg_backend_pid();", transaction: tx);
            string myXid = await conn.ExecuteScalarAsync<string>("SELECT pg_current_xact_id()::text;", transaction: tx) ?? "";

            // Определяем порядок захвата строчных блокировок:
            // - Уязвимый вариант: сначала блокируем отправителя, потом получателя (при встречных переводах 1->2 и 2->1 гарантирован Deadlock!).
            // - Защищённый вариант: ВСЕГДА блокируем сначала меньший Id, потом больший Id (цикл в графе ожидания математически невозможен!).
            int firstLockId = preventDeadlockByOrdering ? Math.Min(fromWalletId, toWalletId) : fromWalletId;
            int secondLockId = preventDeadlockByOrdering ? Math.Max(fromWalletId, toWalletId) : toWalletId;

            // Шаг 1. Захватываем блокировку на ПЕРВЫЙ кошелёк
            await conn.ExecuteAsync("""
                SELECT "Id" FROM "Wallets" WHERE "Id" = @FirstId FOR NO KEY UPDATE;
                """, new { FirstId = firstLockId }, tx);

            // Пауза, чтобы встречная транзакция успела захватить свой первый кошелёк
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

            // Шаг 2. Пытаемся захватить блокировку на ВТОРОЙ кошелёк (здесь замкнётся круг Deadlock, если порядок разный!)
            await conn.ExecuteAsync("""
                SELECT "Id" FROM "Wallets" WHERE "Id" = @SecondId FOR NO KEY UPDATE;
                """, new { SecondId = secondLockId }, tx);

            // Шаг 3. Проверяем баланс отправителя и выполняем перевод
            decimal senderBalance = await conn.ExecuteScalarAsync<decimal>(
                """SELECT "Balance" FROM "Wallets" WHERE "Id" = @FromId;""",
                new { FromId = fromWalletId }, tx);

            if (senderBalance < amount)
            {
                await tx.RollbackAsync();
                return BadRequest($"Недостаточно средств на кошельке Id={fromWalletId} (текущий баланс: {senderBalance}$).");
            }

            await conn.ExecuteAsync("""
                UPDATE "Wallets" SET "Balance" = "Balance" - @Amount WHERE "Id" = @FromId;
                UPDATE "Wallets" SET "Balance" = "Balance" + @Amount WHERE "Id" = @ToId;
                """, new { Amount = amount, FromId = fromWalletId, ToId = toWalletId }, tx);

            await tx.CommitAsync();

            var updatedPair = await conn.QueryAsync("""
                SELECT "Id", "OwnerName", "Balance"
                FROM "Wallets"
                WHERE "Id" IN (@FromId, @ToId)
                ORDER BY "Id";
                """, new { FromId = fromWalletId, ToId = toWalletId });

            return Ok(new
            {
                Status = "✅ Перевод успешно завершён без взаимоблокировки!",
                BackendPid = myPid,
                TransactionXid = myXid,
                LockAcquisitionOrder = $"Сначала Id={firstLockId} -> затем Id={secondLockId}",
                DeadlockProtectionEnabled = preventDeadlockByOrdering,
                UpdatedWallets = updatedPair
            });
        }
        catch (PostgresException pgEx) when (pgEx.SqlState == "40P01")
        {
            return Conflict(new
            {
                Status = "💀 ОБНАРУЖЕНА И РАЗОРВАНА ВЗАИМОБЛОКИРОВКА (DEADLOCK — SQLSTATE 40P01)!",
                PostgresErrorCode = pgEx.SqlState,
                PostgresMessage = pgEx.MessageText,
                WaitForGraphDetailFromPostgres = pgEx.Detail,
                HintFromPostgres = pgEx.Hint,
                HowPostgresSolvedIt = new[]
                {
                    "1. Две транзакции заблокировали ресурсы крест-накрест (1->2 и 2->1) и встали в вечное ожидание друг друга.",
                    "2. Спустя deadlock_timeout (по умолчанию ровно 1 секунда) фоновый детектор PostgreSQL построил граф ожидания (Wait-For Graph) и обнаружил замкнутый цикл.",
                    "3. PostgreSQL принудительно убил эту транзакцию с ошибкой 40P01 (сделав ей ROLLBACK), благодаря чему встречная транзакция смогла успешно завершиться!",
                    "4. КАК ИСПРАВИТЬ НАВСЕГДА: включите preventDeadlockByOrdering = true (захват блокировок строго по ORDER BY Id ASC)!"
                }
            });
        }
    }
}
