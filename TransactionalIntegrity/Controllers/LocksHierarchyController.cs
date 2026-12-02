using System.Diagnostics;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace TransactionalIntegrity.Controllers;

/// <summary>
/// Блок 2 Лекции №10: Иерархия блокировок в PostgreSQL — блокировки уровня таблицы (Table-level locks)
/// и 4 режима блокировок уровня строки (Row-level locks: FOR UPDATE, FOR NO KEY UPDATE, FOR SHARE, FOR KEY SHARE),
/// а также режимы NOWAIT и SKIP LOCKED.
/// </summary>
[ApiController]
[Route("api/locks")]
public class LocksHierarchyController : ControllerBase
{
    private readonly string _connectionString;

    public LocksHierarchyController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    // =========================================================================
    // ОПЫТ 1: БЛОКИРОВКИ УРОВНЯ ТАБЛИЦЫ (TABLE-LEVEL LOCKS: ACCESS EXCLUSIVE vs SHARE)
    // =========================================================================

    /// <summary>
    /// Опыт 1 (Вкладка 1): Захватить блокировку всей таблицы Wallets (ACCESS EXCLUSIVE или SHARE) на N секунд.
    /// </summary>
    /// <remarks>
    /// Как показывать на лекции:
    /// 1. Сценарий Self-DoS (useAccessExclusive = true — аналог ALTER TABLE / DROP TABLE / VACUUM FULL):
    ///    Запустите во Вкладке 1. Пока идут 10 секунд, во Вкладке 2 вызовите `1-helper-probe-table` (обычный SELECT).
    ///    Даже безобидный SELECT ЗАМРЁТ в очереди, так как ACCESS EXCLUSIVE несовместим ни с чем (даже с ACCESS SHARE)!
    /// 2. Сценарий CREATE INDEX без CONCURRENTLY (useAccessExclusive = false -> режим SHARE):
    ///    Обычный SELECT во Вкладке 2 пройдёт за 1 мс, а вот попытка UPDATE замрёт до конца удержания блокировки!
    /// </remarks>
    [HttpPost("1-table-lock-demo")]
    public async Task<IActionResult> HoldTableLock(
        [FromQuery] bool useAccessExclusive = true,
        [FromQuery] int holdSeconds = 10)
    {
        string modeSql = useAccessExclusive ? "ACCESS EXCLUSIVE" : "SHARE";

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            int backendPid = await conn.ExecuteScalarAsync<int>("SELECT pg_backend_pid();", transaction: tx);

            await conn.ExecuteAsync($"LOCK TABLE \"Wallets\" IN {modeSql} MODE;", transaction: tx);

            await Task.Delay(TimeSpan.FromSeconds(holdSeconds));

            await tx.CommitAsync();

            return Ok(new
            {
                HolderBackendPid = backendPid,
                TableLocked = "Wallets",
                TableLockMode = modeSql,
                HeldDurationSeconds = holdSeconds,
                RealWorldTrigger = useAccessExclusive
                    ? "ALTER TABLE, DROP TABLE, TRUNCATE, VACUUM FULL — блокирует ВООБЩЕ ВСЁ, включая обычные SELECT (ACCESS SHARE)!"
                    : "CREATE INDEX (без слова CONCURRENTLY) — разрешает чтение SELECT, но полностью замораживает INSERT/UPDATE/DELETE!"
            });
        }
        catch (PostgresException pgEx) when (pgEx.SqlState == "57P01")
        {
            return Conflict(new
            {
                Status = "💥 СЕССИЯ ПРИНУДИТЕЛЬНО УНИЧТОЖЕНА АДМИНИСТРАТОРОМ (SQLSTATE 57P01)!",
                PostgresErrorCode = pgEx.SqlState,
                PostgresMessage = pgEx.MessageText,
                Explanation = "Офицер ИБ / DBA вызвал pg_terminate_backend() для снятия зависшей блокировки таблицы. Транзакция автоматически откачена (ROLLBACK)!"
            });
        }
        catch (NpgsqlException npgEx)
        {
            return Conflict(new
            {
                Status = "💥 СОЕДИНЕНИЕ РАЗОРВАНО АДМИНИСТРАТОРОМ СУБД (pg_terminate_backend)!",
                Details = npgEx.Message,
                Explanation = "Блокирующая транзакция была принудительно снята, все ожидавшие запросы разблокированы."
            });
        }
    }

    /// <summary>
    /// Опыт 1 (Вкладка 2): Проверить доступность таблицы Wallets (SELECT или UPDATE) и замерить время ожидания в очереди блокировок!
    /// </summary>
    [HttpPost("1-helper-probe-table")]
    public async Task<IActionResult> ProbeTableUnderLock(
        [FromQuery] bool tryWriteUpdate = false,
        [FromQuery] int lockTimeoutSeconds = 15)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            // Защитный тайм-аут ожидания блокировки (лучшая практика продакшена!)
            await conn.ExecuteAsync($"SET LOCAL lock_timeout = '{lockTimeoutSeconds}s';", transaction: tx);

            if (tryWriteUpdate)
            {
                await conn.ExecuteAsync(
                    """UPDATE "Wallets" SET "Balance" = "Balance" WHERE "Id" = 1;""",
                    transaction: tx);
            }
            else
            {
                await conn.ExecuteScalarAsync<decimal>(
                    """SELECT "Balance" FROM "Wallets" WHERE "Id" = 1;""",
                    transaction: tx);
            }

            await tx.CommitAsync();
            sw.Stop();

            return Ok(new
            {
                OperationAttempted = tryWriteUpdate ? "UPDATE (требует ROW EXCLUSIVE)" : "SELECT (требует ACCESS SHARE)",
                WaitedMilliseconds = sw.ElapsedMilliseconds,
                WasBlocked = sw.ElapsedMilliseconds >= 500,
                Verdict = sw.ElapsedMilliseconds >= 500
                    ? $"⏳ Запрос простоял в очереди блокировок {sw.ElapsedMilliseconds} мс, ожидая освобождения таблицы!"
                    : "⚡ Выполнился мгновенно (режимы блокировок совместимы)!"
            });
        }
        catch (PostgresException pgEx) when (pgEx.SqlState == "55P03")
        {
            sw.Stop();
            return Conflict(new
            {
                Status = "⏱️ Сработал защитный lock_timeout (SQLSTATE 55P03)!",
                WaitedMilliseconds = sw.ElapsedMilliseconds,
                PostgresMessage = pgEx.MessageText,
                SecurityLesson = "На продакшене всегда ставят lock_timeout (например, 2-3 сек), чтобы зависшая миграция не положила все рабочие потоки веб-сервера!"
            });
        }
    }

    // =========================================================================
    // ОПЫТ 2: ЗАЧЕМ В POSTGRESQL 4 СТРОЧНЫХ БЛОКИРОВКИ? (FOR UPDATE vs FOR NO KEY UPDATE + Внешние ключи)
    // =========================================================================

    /// <summary>
    /// Опыт 2 (Вкладка 1): Заблокировать строку кошелька Alice (Id=1) режимом FOR UPDATE или FOR NO KEY UPDATE.
    /// </summary>
    /// <remarks>
    /// Как показать разницу между FOR UPDATE и FOR NO KEY UPDATE:
    /// 1. Запустите во Вкладке 1 с `useForNoKeyUpdate = false` (грубый `FOR UPDATE`).
    ///    Во Вкладке 2 нажмите `2-helper-insert-audit-log` (запись события безопасности в дочернюю таблицу WalletAuditLogs).
    ///    Вкладка 2 ЗАВИСНЕТ на все 10 секунд! Почему? Потому что INSERT в дочернюю таблицу проверяет внешний ключ WalletId=1
    ///    и берёт на кошельке Alice блокировку `FOR KEY SHARE`, которая КОНФЛИКТУЕТ с `FOR UPDATE`!
    /// 2. Повторите с `useForNoKeyUpdate = true` (`FOR NO KEY UPDATE` — обещаем не менять Primary Key Id).
    ///    Теперь запись в журнал безопасности во Вкладке 2 пройдёт МГНОВЕННО (за 2 мс), пока Вкладка 1 всё ещё держит блокировку!
    /// 3. Бонус: пока Вкладка 1 висит, вызовите `GET /api/mvcc/4-xray-raw-8kb-page` — вы увидите в поле xmax строки Alice
    ///    XID нашей транзакции с флагом `HEAP_XMAX_LOCK_ONLY`! Так PostgreSQL хранит строчные блокировки прямо на диске без переполнения ОЗУ!
    /// </remarks>
    [HttpPost("2-row-lock-parent-wallet")]
    public async Task<IActionResult> HoldRowLockOnAliceWallet(
        [FromQuery] bool useForNoKeyUpdate = false,
        [FromQuery] int holdSeconds = 10)
    {
        string lockClause = useForNoKeyUpdate ? "FOR NO KEY UPDATE" : "FOR UPDATE";

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            // Выделяем реальный XID, чтобы блокировка отпечаталась в поле xmax на странице 8 КБ
            string lockerXid = await conn.ExecuteScalarAsync<string>(
                "SELECT pg_current_xact_id()::text;", transaction: tx) ?? "";

            var wallet = await conn.QueryFirstAsync($"""
                SELECT "Id", "OwnerName", "Balance"
                FROM "Wallets"
                WHERE "Id" = 1
                {lockClause};
                """, transaction: tx);

            await Task.Delay(TimeSpan.FromSeconds(holdSeconds));

            await tx.CommitAsync();

            return Ok(new
            {
                LockerTransactionXid = lockerXid,
                LockedWallet = wallet,
                RowLockModeUsed = lockClause,
                HeldSeconds = holdSeconds,
                ImpactOnForeignKeys = useForNoKeyUpdate
                    ? "✅ FOR NO KEY UPDATE совместим с FOR KEY SHARE — дочерние таблицы (журнал аудита ИБ, платежи) продолжают свободно вставлять записи!"
                    : "❌ FOR UPDATE блокирует даже FOR KEY SHARE — все INSERT в дочерние таблицы по этому кошельку замораживаются!"
            });
        }
        catch (PostgresException pgEx) when (pgEx.SqlState == "57P01")
        {
            return Conflict(new
            {
                Status = "💥 СЕССИЯ ПРИНУДИТЕЛЬНО УНИЧТОЖЕНА АДМИНИСТРАТОРОМ (SQLSTATE 57P01: pg_terminate_backend)!",
                PostgresErrorCode = pgEx.SqlState,
                PostgresMessage = pgEx.MessageText
            });
        }
        catch (NpgsqlException npgEx)
        {
            return Conflict(new
            {
                Status = "💥 СОЕДИНЕНИЕ РАЗОРВАНО АДМИНИСТРАТОРОМ СУБД (pg_terminate_backend)!",
                Details = npgEx.Message
            });
        }
    }

    /// <summary>
    /// Опыт 2 (Вкладка 2): Записать событие ИБ в дочернюю таблицу WalletAuditLogs (автоматически запрашивает FOR KEY SHARE на родителе).
    /// </summary>
    [HttpPost("2-helper-insert-audit-log")]
    public async Task<IActionResult> InsertChildAuditLog(
        [FromQuery] int walletId = 1,
        [FromQuery] string eventText = "SIEM: Вход в аккаунт с нового устройства")
    {
        var sw = Stopwatch.StartNew();

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        int logId = await conn.ExecuteScalarAsync<int>("""
            INSERT INTO "WalletAuditLogs" ("WalletId", "EventDescription", "CreatedAtUtc")
            VALUES (@WalletId, @EventText, NOW() AT TIME ZONE 'utc')
            RETURNING "Id";
            """, new { WalletId = walletId, EventText = eventText }, tx);

        await tx.CommitAsync();
        sw.Stop();

        return Ok(new
        {
            InsertedAuditLogId = logId,
            TargetWalletId = walletId,
            ImplicitLockRequestedOnParentWallet = "FOR KEY SHARE (проверка целостности внешнего ключа Foreign Key)",
            WaitedMilliseconds = sw.ElapsedMilliseconds,
            Verdict = sw.ElapsedMilliseconds >= 500
                ? $"🚨 Журнал безопасности ПРОСТОЯЛ В БЛОКИРОВКЕ {sw.ElapsedMilliseconds} мс из-за грубого FOR UPDATE на кошельке!"
                : $"⚡ Событие безопасности записано мгновенно за {sw.ElapsedMilliseconds} мс (совместимо с FOR NO KEY UPDATE)!"
        });
    }

    // =========================================================================
    // ОПЫТ 3: ПЕССИМИСТИЧНАЯ БЛОКИРОВКА ПРОТИВ DOUBLE SPEND (FOR UPDATE vs NOWAIT)
    // =========================================================================

    /// <summary>
    /// Опыт 3 (В 2 вкладках одновременно!): Защита от Double Spend через пессимистичную блокировку `SELECT ... FOR UPDATE` (и режим NOWAIT).
    /// </summary>
    /// <remarks>
    /// Сравните с Лекцией №9:
    /// В Лекции №9 мы ставили RepeatableRead (оптимистичный подход), ловили исключение 40001 и писали цикл Retry.
    /// Здесь мы остаёмся на стандартном ReadCommitted, но берём пессимистичную блокировку строки `SELECT ... FOR UPDATE`!
    /// 1. При `useNoWait = false` (обычный FOR UPDATE):
    ///    Запустите снятие 800$ при балансе 1000$ в 2 вкладках одновременно.
    ///    Вкладка 1 спишет 800$ (остаток 200$). Вкладка 2 спокойно подождёт в очереди, перечитает УЖЕ ОБНОВЛЁННЫЙ баланс 200$
    ///    и культурно вернёт `400 Bad Request ("Недостаточно средств")` БЕЗ всяких ошибок 40001 и повторных попыток!
    /// 2. При `useNoWait = true` (`FOR UPDATE NOWAIT` — защита пула потоков от DoS):
    ///    Вкладка 2 не будет висеть 6 секунд, а за 1 мс вернёт отказ `55P03: lock_not_available`!
    /// </remarks>
    [HttpPost("3-pessimistic-withdraw")]
    public async Task<IActionResult> PessimisticWithdraw(
        [FromQuery] decimal amount = 800m,
        [FromQuery] bool useNoWait = false,
        [FromQuery] int delaySeconds = 6)
    {
        var sw = Stopwatch.StartNew();
        string lockModifier = useNoWait ? "FOR NO KEY UPDATE NOWAIT" : "FOR NO KEY UPDATE";

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            // Обычный дефолтный уровень ReadCommitted!
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);

            // Захватываем эксклюзивную строчную блокировку ПЕРЕД проверкой баланса!
            // Если параллельная транзакция уже держит строку:
            // - без NOWAIT: мы ждём её COMMIT, после чего PostgreSQL автоматически отдаёт нам СВЕЖУЮ версию строки!
            // - с NOWAIT: мгновенно получаем исключение 55P03!
            decimal currentBalance = await conn.ExecuteScalarAsync<decimal>($"""
                SELECT "Balance"
                FROM "Wallets"
                WHERE "OwnerName" = 'Alice'
                {lockModifier};
                """, transaction: tx);

            long lockAcquireMs = sw.ElapsedMilliseconds;

            if (currentBalance < amount)
            {
                await tx.RollbackAsync();
                return BadRequest(new
                {
                    Status = "🚫 Отклонено банком (защита от Double Spend сработала штатно!)",
                    WaitedInLockQueueMs = lockAcquireMs,
                    BalanceSeenAfterWaiting = currentBalance,
                    RequestedAmount = amount,
                    Explanation = "Благодаря SELECT ... FOR NO KEY UPDATE вторая транзакция дождалась окончания первой, прочитала актуальный остаток 200$ и штатно отказала в списании без ошибок сериализации!"
                });
            }

            // Имитируем проверку антифрод-системой
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

            decimal newBalance = await conn.ExecuteScalarAsync<decimal>("""
                UPDATE "Wallets"
                SET "Balance" = "Balance" - @Amount
                WHERE "OwnerName" = 'Alice'
                RETURNING "Balance";
                """, new { Amount = amount }, tx);

            await tx.CommitAsync();

            return Ok(new
            {
                Status = "✅ Списание успешно выполнено!",
                LockMode = lockModifier,
                WaitedInLockQueueMs = lockAcquireMs,
                WithdrawnAmount = amount,
                BalanceBefore = currentBalance,
                BalanceAfter = newBalance
            });
        }
        catch (PostgresException pgEx) when (pgEx.SqlState == "55P03")
        {
            sw.Stop();
            return Conflict(new
            {
                Status = "⚡ МГНОВЕННЫЙ ОТКАЗ NOWAIT (SQLSTATE 55P03: lock_not_available)!",
                ElapsedMilliseconds = sw.ElapsedMilliseconds,
                PostgresMessage = pgEx.MessageText,
                Explanation = "Кошелёк Alice прямо сейчас обрабатывается другой транзакцией. Режим NOWAIT мгновенно освободил поток веб-сервера Kestrel (защита от исчерпания Thread Pool при флуде запросами)!"
            });
        }
    }

    // =========================================================================
    // ОПЫТ 4: ОЧЕРЕДЬ ЗАДАЧ БЕЗ ОЖИДАНИЯ — FOR UPDATE SKIP LOCKED
    // =========================================================================

    /// <summary>
    /// Опыт 4 (В 2 вкладках для SOC_Bot_1 и SOC_Bot_2): Параллельная разборка VIP-кошельков через `FOR UPDATE SKIP LOCKED`.
    /// </summary>
    /// <remarks>
    /// Как работают высоконагруженные очереди задач и воркеры SOC:
    /// В таблице Wallets два VIP-клиента: Id=1 (Alice) и Id=3 (Charlie_Corp).
    /// Запустите во Вкладке 1 (`workerName = SOC_Bot_1`) и сразу во Вкладке 2 (`workerName = SOC_Bot_2`):
    /// - При `useSkipLocked = true`: Бот №1 заберёт Alice (Id=1), а Бот №2 НЕ БУДЕТ ждать 8 секунд — он пропустит заблокированную Alice и за 1 мс заберёт в работу Charlie_Corp (Id=3)!
    /// - При `useSkipLocked = false`: Бот №2 упрётся в блокировку Alice и провисит все 8 секунд впустую!
    /// </remarks>
    [HttpPost("4-skip-locked-worker")]
    public async Task<IActionResult> ProcessNextVipWallet(
        [FromQuery] string workerName = "SOC_Bot_1",
        [FromQuery] bool useSkipLocked = true,
        [FromQuery] int processingSeconds = 8)
    {
        var sw = Stopwatch.StartNew();
        string skipClause = useSkipLocked ? "SKIP LOCKED" : "";

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        var pickedWallet = await conn.QueryFirstOrDefaultAsync($"""
            SELECT "Id", "OwnerName", "Balance"
            FROM "Wallets"
            WHERE "IsVip" = true
            ORDER BY "Id"
            FOR NO KEY UPDATE {skipClause}
            LIMIT 1;
            """, transaction: tx);

        long pickTimeMs = sw.ElapsedMilliseconds;

        if (pickedWallet == null)
        {
            return Ok(new
            {
                Worker = workerName,
                PickTimeMs = pickTimeMs,
                Message = "Свободных необработанных VIP-кошельков сейчас нет (все уже взяты в работу другими воркерами)."
            });
        }

        // Имитация длительной проверки транзакций VIP-клиента
        await Task.Delay(TimeSpan.FromSeconds(processingSeconds));

        await tx.CommitAsync();

        return Ok(new
        {
            Worker = workerName,
            UsedSkipLocked = useSkipLocked,
            TimeToPickTaskMs = pickTimeMs,
            ProcessedVipWallet = pickedWallet,
            Explanation = useSkipLocked
                ? $"⚡ Воркер {workerName} за {pickTimeMs} мс взял свободную строку без ожидания чужих блокировок!"
                : $"⏳ Без SKIP LOCKED воркер {workerName} ждал освобождения первой строки {pickTimeMs} мс!"
        });
    }
}
