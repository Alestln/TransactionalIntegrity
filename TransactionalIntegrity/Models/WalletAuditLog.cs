namespace TransactionalIntegrity.Models;

/// <summary>
/// Журнал событий информационной безопасности по кошельку (таблица "WalletAuditLogs").
/// Содержит внешний ключ (Foreign Key) WalletId -> Wallets.Id.
///
/// ЗАЧЕМ НУЖНА ЭТА ТАБЛИЦА В ЛЕКЦИИ №10:
/// Когда SIEM/логгер вставляет запись в дочернюю таблицу WalletAuditLogs (INSERT),
/// PostgreSQL обязан убедиться, что родительский кошелёк в таблице Wallets прямо сейчас никто не удаляет.
/// Для этого PostgreSQL автоматически берёт на строке родителя мягкую блокировку FOR KEY SHARE!
/// - Если кто-то заблокировал кошелёк грубым `FOR UPDATE` — запись логов безопасности ЗАВИСНЕТ!
/// - Если же кошелёк обновляется или заблокирован грамотным `FOR NO KEY UPDATE` — запись логов пройдёт МГНОВЕННО!
/// </summary>
public class WalletAuditLog
{
    public int Id { get; set; }

    /// <summary>
    /// Внешний ключ на таблицу Wallets (Id кошелька).
    /// </summary>
    public int WalletId { get; set; }

    /// <summary>
    /// Описание события безопасности (например, "Вход с нового IP", "Проверка антифрод").
    /// </summary>
    public string EventDescription { get; set; } = string.Empty;

    /// <summary>
    /// Время фиксации события (UTC).
    /// </summary>
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Навигационное свойство на родительский кошелёк.
    /// </summary>
    public Wallet? Wallet { get; set; }
}
