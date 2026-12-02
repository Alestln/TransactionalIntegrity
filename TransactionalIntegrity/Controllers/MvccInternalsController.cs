using System.Text;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace TransactionalIntegrity.Controllers;

/// <summary>
/// Блок 1 Лекции №10: Архитектура MVCC, идентификаторы транзакций (XID, xmin, xmax, ctid),
/// устройство снимков (Snapshot) и рентген физической страницы 8 КБ через расширение pageinspect.
/// </summary>
[ApiController]
[Route("api/mvcc")]
public class MvccInternalsController : ControllerBase
{
    private readonly string _connectionString;

    public MvccInternalsController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    /// <summary>
    /// 1. Ленивая выдача XID и анатомия снимка данных (Snapshot: xmin:xmax:xip_list).
    /// </summary>
    /// <remarks>
    /// Показывает:
    /// 1) Почему обычный SELECT НЕ получает реальный номер транзакции XID (экономия 32-битного счётчика от XID Wraparound).
    /// 2) Как выглядит реальный XID при записи и из каких 3 частей состоит снимок видимости `pg_current_snapshot()`.
    /// </remarks>
    [HttpGet("1-current-snapshot-and-xid")]
    public async Task<IActionResult> InspectSnapshotAndXid()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        // Шаг 1. Открываем транзакцию ТОЛЬКО НА ЧТЕНИЕ и проверяем, выдал ли PostgreSQL реальный XID
        string? readOnlyRealXid;
        string readOnlyVirtualXid;
        string currentSnapshotRaw;

        await using (var readTx = await conn.BeginTransactionAsync())
        {
            readOnlyRealXid = await conn.ExecuteScalarAsync<string?>(
                "SELECT pg_current_xact_id_if_assigned()::text;", transaction: readTx);

            readOnlyVirtualXid = await conn.ExecuteScalarAsync<string>(
                """SELECT virtualxid FROM pg_locks WHERE pid = pg_backend_pid() AND locktype = 'virtualxid' LIMIT 1;""",
                transaction: readTx) ?? "N/A";

            currentSnapshotRaw = await conn.ExecuteScalarAsync<string>(
                "SELECT pg_current_snapshot()::text;", transaction: readTx) ?? "";

            await readTx.CommitAsync();
        }

        // Шаг 2. Открываем транзакцию и принудительно запрашиваем реальный XID (как при INSERT/UPDATE/DELETE)
        string assignedRealXid;
        await using (var writeTx = await conn.BeginTransactionAsync())
        {
            assignedRealXid = await conn.ExecuteScalarAsync<string>(
                "SELECT pg_current_xact_id()::text;", transaction: writeTx) ?? "";
            await writeTx.CommitAsync();
        }

        // Разбираем строку снимка формата "xmin:xmax:xip_list" (например, "750:754:751,752")
        var parts = currentSnapshotRaw.Split(':');
        var snapXmin = parts.Length > 0 ? parts[0] : "";
        var snapXmax = parts.Length > 1 ? parts[1] : "";
        var snapActiveList = parts.Length > 2 && !string.IsNullOrEmpty(parts[2])
            ? parts[2].Split(',')
            : Array.Empty<string>();

        return Ok(new
        {
            ReadOnlyTransaction = new
            {
                VirtualXidInRam = readOnlyVirtualXid,
                RealXidOnDisk = readOnlyRealXid ?? "NULL (Не выдан!)",
                WhyNull = "PostgreSQL выдаёт реальный 32-битный XID лениво — ТОЛЬКО когда транзакция впервые меняет данные (INSERT/UPDATE/DELETE). Читающие запросы обходятся бесплатным VirtualXID в оперативной памяти, чтобы не исчерпать лимит в ~2 млрд транзакций (защита от аварии XID Wraparound)!"
            },
            WriteTransaction = new
            {
                AllocatedRealXid = assignedRealXid,
                Explanation = "Как только транзакция собирается изменить строку, PostgreSQL выделяет ей уникальный возрастающий номер XID."
            },
            SnapshotAnatomy = new
            {
                RawFormat = currentSnapshotRaw,
                SnapshotXmin = snapXmin,
                SnapshotXmax = snapXmax,
                InProgressTransactionsXipList = snapActiveList,
                HowVisibilityWorks = new[]
                {
                    $"1. Все транзакции с номером < {snapXmin} уже завершены (если они закоммичены в журнале pg_xact — их строки ВИДНЫ).",
                    $"2. Все транзакции с номером >= {snapXmax} начались ПОСЛЕ создания нашего снимка — их изменения НЕВИДИМЫ!",
                    $"3. Транзакции из списка активных [{string.Join(", ", snapActiveList)}] были ещё не закоммичены в момент снимка — их изменения тоже НЕВИДИМЫ!",
                    "ГЛАВНАЯ РАЗНИЦА УРОВНЕЙ ИЗОЛЯЦИИ: На уровне READ COMMITTED такой снимок строится ЗАНОВО перед каждым SELECT. На уровнях REPEATABLE READ и SERIALIZABLE снимок строится ОДИН РАЗ при первом запросе и замораживается до конца транзакции!"
                }
            }
        });
    }

    /// <summary>
    /// 2. Просмотр скрытых системных колонок PostgreSQL (ctid, xmin, xmax, cmin, cmax) у всех строк Wallets.
    /// </summary>
    [HttpGet("2-hidden-row-columns")]
    public async Task<IActionResult> GetHiddenSystemColumns()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var rows = await conn.QueryAsync("""
            SELECT
                ctid::text AS "Ctid_PhysicalLocation",
                xmin::text AS "Xmin_CreatorXid",
                xmax::text AS "Xmax_DeleterOrLockerXid",
                cmin::text AS "Cmin_CommandIndex",
                "Id",
                "OwnerName",
                "Balance",
                "IsVip"
            FROM "Wallets"
            ORDER BY "Id";
            """);

        return Ok(new
        {
            Legend = new
            {
                ctid = "Физический адрес версии строки в файле таблицы: (НомерСтраницы_8КБ, НомерЯчейки_LinePointer). Например, (0,1) — нулевая страница, первая ячейка.",
                xmin = "XID транзакции, которая СОЗДАЛА эту физическую версию строки (через INSERT или UPDATE).",
                xmax = "0 — если строку никто не удалял и никогда не блокировал. Если не 0 — это XID транзакции, которая УДАЛИЛА/ОБНОВИЛА строку ИЛИ повесила строчную блокировку (например, у Alice и Bob при засеве дочерних логов WalletAuditLogs база автоматически брала FOR KEY SHARE, поэтому их xmax хранит XID с флагом HEAP_XMAX_LOCK_ONLY — строка жива!)."
            },
            VisibleRows = rows
        });
    }

    /// <summary>
    /// 3. Доказательство того, что UPDATE в PostgreSQL = DELETE старой версии + INSERT новой версии по новому адресу ctid!
    /// </summary>
    [HttpPost("3-update-creates-new-physical-tuple")]
    public async Task<IActionResult> UpdateCreatesNewTuple(
        [FromQuery] int walletId = 1,
        [FromQuery] decimal deltaAmount = 50m)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        await using var tx = await conn.BeginTransactionAsync();

        var before = await conn.QueryFirstOrDefaultAsync("""
            SELECT
                ctid::text AS "Ctid",
                xmin::text AS "Xmin",
                xmax::text AS "Xmax",
                "Id",
                "OwnerName",
                "Balance"
            FROM "Wallets"
            WHERE "Id" = @Id;
            """, new { Id = walletId }, tx);

        if (before == null)
            return NotFound($"Кошелёк с Id={walletId} не найден.");

        var currentXid = await conn.ExecuteScalarAsync<string>(
            "SELECT pg_current_xact_id()::text;", transaction: tx);

        await conn.ExecuteAsync("""
            UPDATE "Wallets"
            SET "Balance" = "Balance" + @Delta
            WHERE "Id" = @Id;
            """, new { Id = walletId, Delta = deltaAmount }, tx);

        var after = await conn.QueryFirstOrDefaultAsync("""
            SELECT
                ctid::text AS "Ctid",
                xmin::text AS "Xmin",
                xmax::text AS "Xmax",
                "Id",
                "OwnerName",
                "Balance"
            FROM "Wallets"
            WHERE "Id" = @Id;
            """, new { Id = walletId }, tx);

        await tx.CommitAsync();

        // Выполняем лёгкое чтение после COMMIT, чтобы PostgreSQL сразу проставил Hint Bits (HEAP_XMAX_COMMITTED / HEAP_XMIN_COMMITTED) на странице 8 КБ
        await conn.ExecuteScalarAsync<int>("""SELECT COUNT(*) FROM "Wallets";""");

        return Ok(new
        {
            ExecutingTransactionXid = currentXid,
            BeforeUpdate = before,
            AfterUpdate = after,
            WhatHappenedOnDisk = new[]
            {
                $"1. Старая версия строки по адресу {before.Ctid} НЕ БЫЛА перезаписана! В её поле xmax был вписан наш XID = {currentXid} (теперь для новых транзакций она стала «мёртвым кортежем» — Dead Tuple).",
                $"2. В конец свободной области 8-килобайтной страницы была записана НОВАЯ физическая версия строки по новому адресу {after?.Ctid} с xmin = {currentXid} и новым балансом!",
                "3. Теперь вызовите метод GET /api/mvcc/4-xray-raw-8kb-page, чтобы своими глазами увидеть ОБЕ версии строки (живую и мёртвую), лежащие рядом на диске!"
            }
        });
    }

    /// <summary>
    /// 4. 🔬 КРИМИНАЛИСТИЧЕСКИЙ РЕНТГЕН СТРАНИЦЫ 8 КБ (через pageinspect): видит живые, мёртвые и откаченные (ROLLBACK) строки!
    /// </summary>
    /// <remarks>
    /// Обычный SELECT скрывает удалённые и старые версии строк.
    /// Этот метод читает сырые 8192 байта нулевой страницы таблицы "Wallets" напрямую через расширение `pageinspect`,
    /// расшифровывает битовую маску `t_infomask` и показывает, что удалённые данные физически лежат на диске до прихода VACUUM!
    /// </remarks>
    [HttpGet("4-xray-raw-8kb-page")]
    public async Task<IActionResult> XrayRaw8KbPage([FromQuery] int pageNumber = 0)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        int totalPages = await conn.ExecuteScalarAsync<int>(
            """SELECT (pg_relation_size('"Wallets"') / current_setting('block_size')::int)::int;""");

        if (pageNumber < 0 || pageNumber >= totalPages)
        {
            return BadRequest(new
            {
                Message = $"Страница №{pageNumber} не существует в таблице Wallets (сейчас физических страниц по 8 КБ: {totalPages}, доступные номера: 0..{Math.Max(0, totalPages - 1)})."
            });
        }

        // 1. Читаем 24-байтный заголовок физической страницы 8 КБ
        var header = await conn.QueryFirstAsync<RawPageHeaderDto>("""
            SELECT
                lsn::text AS "Lsn",
                checksum AS "Checksum",
                lower AS "PdLower",
                upper AS "PdUpper",
                special AS "PdSpecial",
                pagesize AS "PageSize"
            FROM page_header(get_raw_page('"Wallets"', @PageNo));
            """, new { PageNo = pageNumber });

        // 2. Читаем массив указателей (Line Pointers / ItemIdData) и заголовки всех физических кортежей (Heap Tuples)
        var rawItems = (await conn.QueryAsync<RawHeapItemDto>("""
            SELECT
                lp AS "Lp",
                lp_off AS "LpOff",
                lp_flags AS "LpFlags",
                lp_len AS "LpLen",
                t_xmin::text AS "TXmin",
                t_xmax::text AS "TXmax",
                t_ctid::text AS "TCtid",
                t_infomask AS "TInfomask",
                t_infomask2 AS "TInfomask2",
                t_hoff AS "THoff",
                t_data AS "TData"
            FROM heap_page_items(get_raw_page('"Wallets"', @PageNo))
            ORDER BY lp;
            """, new { PageNo = pageNumber })).ToList();

        var decodedTuples = rawItems.Select(item =>
        {
            string lpFlagMeaning = item.LpFlags switch
            {
                0 => "0 = LP_UNUSED (Ячейка полностью очищена процессом VACUUM и готова к переиспользованию!)",
                1 => "1 = LP_NORMAL (Указатель хранит смещение на физический кортеж внизу страницы)",
                2 => "2 = LP_REDIRECT (Перенаправление цепочки HOT-обновления внутри страницы)",
                3 => "3 = LP_DEAD (Указатель помечен мёртвым, кортеж удалён)",
                _ => item.LpFlags.ToString()
            };

            var flags = DecodeInfomask(item.TInfomask, item.TInfomask2);
            var (decodedId, extractedOwnerText) = ExtractWalletPreviewFromRawBytes(item.TData);
            string lifecycleStatus = DetermineTupleLifecycle(item);

            return new
            {
                LinePointerIndex = item.Lp,
                PhysicalCtid = $"({pageNumber},{item.Lp})",
                LinePointerFlag = lpFlagMeaning,
                ByteOffsetIn8KbPage = item.LpOff,
                TupleLengthBytes = item.LpLen,
                TupleHeader = item.LpLen > 0 ? new
                {
                    t_xmin = item.TXmin,
                    t_xmax = item.TXmax,
                    t_ctid_NextVersionLink = item.TCtid,
                    ChainNote = item.TCtid != null && item.TCtid != $"({pageNumber},{item.Lp})"
                        ? $"🔗 Цепочка версий! Эта устаревшая версия ссылается на свою новую версию по адресу {item.TCtid}!"
                        : "Актуальный конец цепочки (ссылается сам на себя)",
                    DecodedInfomaskFlags = flags
                } : null,
                ForensicDataPreview = item.LpLen > 0 ? new
                {
                    LifecycleVerdict = lifecycleStatus,
                    DecodedWalletId = decodedId,
                    DecodedOwnerNameFromRawBytes = extractedOwnerText
                } : null
            };
        }).ToList();

        int freeSpaceBytes = header.PdUpper - header.PdLower;

        return Ok(new
        {
            PageSummary = new
            {
                TableName = "Wallets",
                PageNumber = pageNumber,
                TotalPageSizeBytes = header.PageSize,
                HeaderAndLinePointersEndAtByte_PdLower = header.PdLower,
                TuplesDataStartsAtByte_PdUpper = header.PdUpper,
                FreeUnallocatedSpaceBytes = freeSpaceBytes,
                FreeSpacePercent = Math.Round(freeSpaceBytes * 100.0 / header.PageSize, 1),
                ArchitectureNote = "Указатели (Line Pointers, по 4 байта) растут СВЕРХУ ВНИЗ (от 24 байта к pd_lower ->), а сами строки (Heap Tuples) укладываются СНИЗУ ВВЕРХ (<- от 8192 байта к pd_upper) навстречу друг другу!"
            },
            TotalSlotsCount = decodedTuples.Count,
            PhysicalSlotsOn8KbPage = decodedTuples
        });
    }

    /// <summary>
    /// 5. Почему ROLLBACK в PostgreSQL мгновенный? Вставляем строку хакера, делаем ROLLBACK и находим её след на странице 8 КБ!
    /// </summary>
    [HttpPost("5-rollback-leaves-aborted-tuple-on-page")]
    public async Task<IActionResult> DemoRollbackForensicTrace(
        [FromQuery] string abortedOwnerName = "Ghost_Hacker_Rollback")
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        string abortedXid;
        string physicalCtidBeforeRollback;

        await using (var tx = await conn.BeginTransactionAsync())
        {
            abortedXid = await conn.ExecuteScalarAsync<string>(
                "SELECT pg_current_xact_id()::text;", transaction: tx) ?? "";

            physicalCtidBeforeRollback = await conn.ExecuteScalarAsync<string>("""
                INSERT INTO "Wallets" ("OwnerName", "Balance", "IsVip")
                VALUES (@Name, 9999999.00, true)
                RETURNING ctid::text;
                """, new { Name = abortedOwnerName }, tx) ?? "";

            // НАМЕРЕННО ОТМЕНЯЕМ ТРАНЗАКЦИЮ!
            await tx.RollbackAsync();
        }

        // Проверяем через обычный SELECT — строки нигде нет!
        int visibleCount = await conn.ExecuteScalarAsync<int>(
            """SELECT COUNT(*) FROM "Wallets" WHERE "OwnerName" = @Name;""",
            new { Name = abortedOwnerName });

        return Ok(new
        {
            AbortedTransactionXid = abortedXid,
            PhysicalSlotWrittenBeforeRollback = physicalCtidBeforeRollback,
            VisibleViaNormalSelectCount = visibleCount,
            WhyRollbackIsInstantInPostgres = new[]
            {
                $"1. Во время INSERT PostgreSQL уже записал байты строки '{abortedOwnerName}' на страницу 8 КБ в слот {physicalCtidBeforeRollback} с xmin = {abortedXid}.",
                $"2. Когда мы вызвали ROLLBACK, PostgreSQL НЕ СТАЛ стирать эти байты со страницы диска! Он просто поставил статус ABORTED для транзакции #{abortedXid} в журнале коммитов (CLOG / pg_xact — всего 2 бита!).",
                "3. Поэтому ROLLBACK даже 10 миллионов строк в PostgreSQL выполняется за доли миллисекунды!",
                $"4. ПРОВЕРЬТЕ СЕЙЧАС (Форензика!): Вызовите GET /api/mvcc/4-xray-raw-8kb-page — в слоте {physicalCtidBeforeRollback} вы физически обнаружите строку '{abortedOwnerName}', невидимую для обычного SELECT!"
            }
        });
    }

    /// <summary>
    /// 6. Запуск сборщика мусора VACUUM: очистка мёртвых и откаченных версий строк и освобождение места на странице 8 КБ.
    /// </summary>
    [HttpPost("6-run-vacuum-and-compact-page")]
    public async Task<IActionResult> RunVacuumOnWallets()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var beforeHeader = await conn.QueryFirstAsync<RawPageHeaderDto>(
            """SELECT lower AS "PdLower", upper AS "PdUpper", pagesize AS "PageSize" FROM page_header(get_raw_page('"Wallets"', 0));""");

        // VACUUM нельзя выполнять внутри блока транзакции BEGIN..COMMIT, выполняем напрямую
        await conn.ExecuteAsync("""VACUUM "Wallets";""");

        var afterHeader = await conn.QueryFirstAsync<RawPageHeaderDto>(
            """SELECT lower AS "PdLower", upper AS "PdUpper", pagesize AS "PageSize" FROM page_header(get_raw_page('"Wallets"', 0));""");

        int freeBefore = beforeHeader.PdUpper - beforeHeader.PdLower;
        int freeAfter = afterHeader.PdUpper - afterHeader.PdLower;

        return Ok(new
        {
            Action = "VACUUM \"Wallets\"",
            FreeSpaceBeforeVacuumBytes = freeBefore,
            FreeSpaceAfterVacuumBytes = freeAfter,
            ReclaimedBytesOnPage0 = freeAfter - freeBefore,
            Explanation = new[]
            {
                "Обычный VACUUM (без слова FULL) НЕ блокирует чтение и запись в таблицу!",
                "Он находит мёртвые версии строк (которые больше не нужны ни одному активному снимку Snapshot), сдвигает живые кортежи плотнее к концу страницы (увеличивая pd_upper) и переводит освободившиеся ячейки в статус LP_UNUSED.",
                "Вызовите GET /api/mvcc/4-xray-raw-8kb-page — мёртвые строки и следы хакера физически стёрты с диска!"
            }
        });
    }

    // =========================================================================
    // ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ ДЕКОДИРОВАНИЯ ЗАГОЛОВКОВ СТРАНИЦЫ И БИТОВЫХ МАСОК
    // =========================================================================

    private static List<string> DecodeInfomask(int? infomask, int? infomask2)
    {
        var result = new List<string>();
        if (infomask == null) return result;

        int m = infomask.Value;

        if ((m & 0x0300) == 0x0300)
            result.Add("HEAP_XMIN_FROZEN (0x0300): Создатель заморожен (защита от переполнения 32-битного XID)");
        else if ((m & 0x0100) != 0)
            result.Add("HEAP_XMIN_COMMITTED (0x0100): Hint Bit — создатель (xmin) подтверждённо закоммичен");
        else if ((m & 0x0200) != 0)
            result.Add("HEAP_XMIN_INVALID (0x0200): Hint Bit — создатель (xmin) откатился (ROLLBACK)!");

        if ((m & 0x0080) != 0)
            result.Add("🔒 HEAP_XMAX_LOCK_ONLY (0x0080): Внимание! Поле xmax используется ТОЛЬКО для строчной блокировки (строка НЕ удалена!)");

        if ((m & 0x1000) != 0)
            result.Add("👥 HEAP_XMAX_IS_MULTI (0x1000): В xmax записан MultiXactId (несколько читателей держат блокировку одновременно)");

        if ((m & 0x0400) != 0)
            result.Add("HEAP_XMAX_COMMITTED (0x0400): Удалитель (xmax) закоммичен — эта версия строки УСТАРЕЛА / УДАЛЕНА");

        if ((m & 0x0800) != 0)
            result.Add("HEAP_XMAX_INVALID (0x0800): Поле xmax пусто (0) либо удалявшая транзакция откатилась — строка ЖИВА");

        if ((m & 0x2000) != 0)
            result.Add("HEAP_UPDATED (0x2000): Эта строка была создана в результате операции UPDATE");

        if (infomask2 != null)
        {
            int m2 = infomask2.Value;
            if ((m2 & 0x4000) != 0)
                result.Add("🔥 HEAP_HOT_UPDATED (0x4000): Обновлена по быстрой цепочке HOT внутри одной страницы (без перестройки индексов)");
            if ((m2 & 0x8000) != 0)
                result.Add("🔥 HEAP_ONLY_TUPLE (0x8000): HOT-кортеж (на него ссылается предыдущая ячейка страницы)");
        }

        return result;
    }

    private static string DetermineTupleLifecycle(RawHeapItemDto item)
    {
        if (item.LpFlags == 0) return "🧹 СВОБОДНЫЙ СЛОТ (Очищен VACUUM)";
        if (item.LpFlags == 2) return "↪️ HOT-ПЕРЕНАПРАВЛЕНИЕ (LP_REDIRECT)";
        if (item.LpFlags == 3 || item.LpLen == 0) return "💀 LP_DEAD (Кортеж удалён, слот ждёт очистки)";

        int m = item.TInfomask ?? 0;

        if ((m & 0x0200) != 0)
            return "👻 ФАНТОМ ОТКАТА (ROLLBACK — xmin отменён, строка мертва с рождения, но её байты ещё на диске!)";

        if ((m & 0x0080) != 0 && item.TXmax != "0")
            return $"🔒 ЖИВАЯ СТРОКА + ЗАБЛОКИРОВАНА (транзакция XID={item.TXmax} держит строчную блокировку в поле xmax!)";

        if ((m & 0x0400) != 0)
            return $"💀 МЁРТВАЯ ВЕРСИЯ СТРОКИ (Dead Tuple — заменена или удалена транзакцией XID={item.TXmax}, ждёт VACUUM)";

        if (item.TXmax != "0" && (m & 0x0800) == 0)
            return $"⏳ В ПРОЦЕССЕ ИЗМЕНЕНИЯ / ИЛИ МЕРТВА (xmax={item.TXmax}, Hint Bits ещё не проставлены или транзакция активна)";

        return "✅ ЖИВАЯ АКТУАЛЬНАЯ СТРОКА (Live Tuple)";
    }

    private static (int? walletId, string extractedText) ExtractWalletPreviewFromRawBytes(byte[]? data)
    {
        if (data == null || data.Length < 5)
            return (null, string.Empty);

        // 1-я колонка таблицы Wallets — "Id" (4-байтный integer Little-Endian)
        int walletId = BitConverter.ToInt32(data, 0);

        // 2-я колонка — "OwnerName" (тип text в формате PostgreSQL varlena)
        byte firstHeaderByte = data[4];
        if ((firstHeaderByte & 0x01) == 0x01)
        {
            // Короткий 1-байтный заголовок varlena (1B): длина = (header >> 1) - 1
            int strLen = (firstHeaderByte >> 1) - 1;
            if (strLen > 0 && 5 + strLen <= data.Length)
            {
                return (walletId, Encoding.UTF8.GetString(data, 5, strLen));
            }
        }

        // Резервный разбор печатных символов, если выравнивание нестандартное
        var sb = new StringBuilder();
        for (int i = 4; i < data.Length; i++)
        {
            if (data[i] >= 32 && data[i] <= 126)
                sb.Append((char)data[i]);
        }

        return (walletId, sb.ToString());
    }

    private sealed class RawPageHeaderDto
    {
        public string Lsn { get; set; } = string.Empty;
        public short Checksum { get; set; }
        public short PdLower { get; set; }
        public short PdUpper { get; set; }
        public short PdSpecial { get; set; }
        public short PageSize { get; set; }
    }

    private sealed class RawHeapItemDto
    {
        public short Lp { get; set; }
        public short LpOff { get; set; }
        public short LpFlags { get; set; }
        public short LpLen { get; set; }
        public string? TXmin { get; set; }
        public string? TXmax { get; set; }
        public string? TCtid { get; set; }
        public int? TInfomask { get; set; }
        public int? TInfomask2 { get; set; }
        public short? THoff { get; set; }
        public byte[]? TData { get; set; }
    }
}
