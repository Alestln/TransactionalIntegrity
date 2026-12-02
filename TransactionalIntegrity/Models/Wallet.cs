namespace TransactionalIntegrity.Models;

/// <summary>
/// Сущность банковского кошелька клиента (таблица "Wallets").
/// В Лекции №10 используется для демонстрации:
/// 1. Скрытых системных колонок MVCC (ctid, xmin, xmax) и рентгена физической страницы 8 КБ (pageinspect).
/// 2. Иерархии блокировок уровня таблицы (Table-level) и уровня строки (Row-level: FOR UPDATE / FOR NO KEY UPDATE / NOWAIT / SKIP LOCKED).
/// 3. Взаимоблокировок (Deadlocks — SQLSTATE 40P01) и мониторинга через системное представление pg_locks.
/// </summary>
public class Wallet
{
    /// <summary>
    /// Первичный ключ (Primary Key). На него ссылается внешний ключ таблицы WalletAuditLogs,
    /// благодаря чему можно наглядно увидеть разницу между FOR UPDATE и FOR NO KEY UPDATE!
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Имя владельца счёта (Alice, Bob и др.).
    /// </summary>
    public string OwnerName { get; set; } = string.Empty;

    /// <summary>
    /// Текущий баланс счёта в долларах.
    /// </summary>
    public decimal Balance { get; set; }

    /// <summary>
    /// Признак VIP-счёта.
    /// </summary>
    public bool IsVip { get; set; }

    /// <summary>
    /// Навигационное свойство: журнал событий безопасности по данному кошельку.
    /// </summary>
    public List<WalletAuditLog> AuditLogs { get; set; } = new();
}
