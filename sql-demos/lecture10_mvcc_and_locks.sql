-- =============================================================================
-- ЛЕКЦИЯ №10: SQL-скрипты для демонстрации MVCC, страниц 8 КБ, блокировок и pg_locks
-- =============================================================================
-- Подключение в JetBrains Rider (вкладка Database):
-- Host: localhost | Port: 5432 | Database: cyberbank | User: postgres | Password: SecretPassword123!
-- =============================================================================

-- Включаем официальное расширение PostgreSQL для побайтового анализа страниц диска (8 КБ):
CREATE EXTENSION IF NOT EXISTS pageinspect;

-- =============================================================================
-- ЧАСТЬ 1. ИДЕНТИФИКАТОРЫ ТРАНЗАКЦИЙ (XID), SNAPSHOT И СКРЫТЫЕ КОЛОНКИ (ctid, xmin, xmax)
-- =============================================================================

-- 1.1. Проверяем ленивое выделение XID:
BEGIN;
SELECT pg_current_xact_id_if_assigned(); -- Вернёт NULL! Читающая транзакция не тратит 32-битный счётчик XID!
SELECT pg_current_snapshot();            -- Формат "xmin:xmax:xip_list" (например, 745:745:)
SELECT pg_current_xact_id();             -- Принудительно выделяет реальный XID (как при INSERT/UPDATE/DELETE)
COMMIT;

-- 1.2. Смотрим скрытые системные поля, которые есть в КАЖДОЙ таблице PostgreSQL:
SELECT
    ctid,   -- Физический адрес кортежа: (номер_страницы_8КБ, номер_ячейки_LinePointer)
    xmin,   -- XID транзакции-создателя версии строки
    xmax,   -- XID транзакции-удалителя ИЛИ владельца строчной блокировки (0 = жива и свободна)
    cmin,   -- Порядковый номер команды внутри транзакции
    "Id",
    "OwnerName",
    "Balance",
    "IsVip"
FROM "Wallets"
ORDER BY "Id";

-- 1.3. Доказываем, что UPDATE в PostgreSQL НЕ перезаписывает строку, а создаёт новую версию!
UPDATE "Wallets" SET "Balance" = "Balance" + 50 WHERE "Id" = 1;

-- Снова смотрим ctid у Alice (Id=1): было (0,1), стало (0,6)!
SELECT ctid, xmin, xmax, "Id", "OwnerName", "Balance" FROM "Wallets" ORDER BY "Id";

-- 1.4. КРИМИНАЛИСТИЧЕСКИЙ РЕНТГЕН СТРАНИЦЫ 8 КБ (видим и живые, и мёртвые версии строк!):
-- Заголовок страницы (pd_lower — конец указателей, pd_upper — начало кортежей снизу):
SELECT lsn, checksum, lower AS pd_lower, upper AS pd_upper, special, pagesize
FROM page_header(get_raw_page('"Wallets"', 0));

-- Все физические ячейки (Line Pointers + Tuple Headers) внутри нулевой страницы 8 КБ:
SELECT
    lp,             -- Номер слота (Line Pointer)
    lp_off,         -- Смещение кортежа в байтах (растёт снизу вверх от 8192!)
    lp_flags,       -- 0=LP_UNUSED (очищено VACUUM), 1=LP_NORMAL, 2=LP_REDIRECT, 3=LP_DEAD
    lp_len,         -- Длина кортежа в байтах
    t_xmin,         -- Кто создал версию
    t_xmax,         -- Кто удалил / заблокировал версию
    t_ctid,         -- На какую следующую версию ссылается (цепочка версий!)
    t_infomask      -- Битовая маска Hint Bits (статусы коммита/отката/блокировки)
FROM heap_page_items(get_raw_page('"Wallets"', 0))
ORDER BY lp;

-- 1.5. Очищаем мёртвые кортежи сборщиком мусора VACUUM и проверяем, как освободилось место:
VACUUM "Wallets";
SELECT lp, lp_off, lp_flags, lp_len, t_xmin, t_xmax, t_ctid
FROM heap_page_items(get_raw_page('"Wallets"', 0))
ORDER BY lp;


-- =============================================================================
-- ЧАСТЬ 2. ИЕРАРХИЯ БЛОКИРОВОК: TABLE-LEVEL И ROW-LEVEL LOCKS
-- =============================================================================

-- ОПЫТ 2.1. Почему грубый FOR UPDATE ломает внешние ключи, а FOR NO KEY UPDATE — нет!
-- [Окно 1]:
BEGIN;
SELECT * FROM "Wallets" WHERE "Id" = 1 FOR UPDATE; -- Блокирует даже первичный ключ Id!

-- [Окно 2]: Пытаемся записать лог безопасности по кошельку Alice (Id=1):
INSERT INTO "WalletAuditLogs" ("WalletId", "EventDescription", "CreatedAtUtc")
VALUES (1, 'Попытка входа в интернет-банк', NOW() AT TIME ZONE 'utc');
-- ОКНО 2 ЗАВИСЛО! Потому что проверка внешнего ключа требует FOR KEY SHARE на родителе!

-- [Окно 1]:
COMMIT; -- Окно 2 тут же отвисает!

-- А теперь повторите то же самое в [Окне 1] с грамотным режимом FOR NO KEY UPDATE:
BEGIN;
SELECT * FROM "Wallets" WHERE "Id" = 1 FOR NO KEY UPDATE;
-- Теперь INSERT в "WalletAuditLogs" в [Окне 2] проходит МГНОВЕННО без ожидания!
COMMIT;


-- =============================================================================
-- ЧАСТЬ 3. МОНИТОРИНГ ЧЕРЕЗ pg_locks И ВЗАИМОБЛОКИРОВКИ (DEADLOCK 40P01)
-- =============================================================================

-- 3.1. Главный запрос ИБ/DBA: Кто кого блокирует прямо сейчас?
SELECT
    blocked.pid AS victim_pid,
    NOW() - blocked.query_start AS waiting_duration,
    blocked.query AS victim_sql,
    blocker.pid AS blocker_pid,
    blocker.state AS blocker_state,
    blocker.query AS blocker_last_sql,
    'SELECT pg_terminate_backend(' || blocker.pid || ');' AS kill_command
FROM pg_stat_activity blocked
CROSS JOIN LATERAL unnest(pg_blocking_pids(blocked.pid)) AS blocker_pid
JOIN pg_stat_activity blocker ON blocker.pid = blocker_pid
WHERE blocked.datname = current_database();

-- 3.2. Детальный просмотр всех замков в системном представлении pg_locks:
SELECT
    l.pid,
    l.locktype,
    l.relation::regclass AS table_name,
    l.page,
    l.tuple,
    l.transactionid,
    l.mode,
    l.granted,
    a.state,
    a.query
FROM pg_locks l
JOIN pg_stat_activity a ON a.pid = l.pid
WHERE a.datname = current_database()
  AND l.pid <> pg_backend_pid()
ORDER BY l.granted ASC, l.pid;

-- 3.3. Классический Deadlock (Смертельные объятия) в двух консолях:
-- [Окно 1 - Перевод от Alice (1) к Bob (2)]:
BEGIN;
UPDATE "Wallets" SET "Balance" = "Balance" - 100 WHERE "Id" = 1;

-- [Окно 2 - Встречный перевод от Bob (2) к Alice (1)]:
BEGIN;
UPDATE "Wallets" SET "Balance" = "Balance" - 50 WHERE "Id" = 2;

-- [Окно 1 - Пытается начислить деньги Bob (2) -> встаёт в ожидание Окна 2]:
UPDATE "Wallets" SET "Balance" = "Balance" + 100 WHERE "Id" = 2;

-- [Окно 2 - Пытается начислить деньги Alice (1) -> круг замкнулся!]:
UPDATE "Wallets" SET "Balance" = "Balance" + 50 WHERE "Id" = 1;
-- ЧЕРЕЗ 1 СЕКУНДУ (deadlock_timeout = 1s): ERROR: deadlock detected (SQLSTATE 40P01)!
-- В Окне 1 сделайте COMMIT;, а в упавшем Окне 2 сделайте ROLLBACK;.
