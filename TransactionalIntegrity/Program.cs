using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TransactionalIntegrity.Data;

namespace TransactionalIntegrity;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // =========================================================================
        // 1. РЕГИСТРАЦИЯ СЕРВИСОВ В DI-КОНТЕЙНЕРЕ
        // =========================================================================
        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();

        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new()
            {
                Title = "Лекция №10: Архитектура MVCC, физическая структура страниц 8 КБ и механизмы блокировок в PostgreSQL 17",
                Version = "v1",
                Description = "Учебный стенд для магистров кибербезопасности: XID, xmin/xmax, ctid, криминалистика страниц через pageinspect, Table/Row-level locks, Deadlock (40P01) и мониторинг pg_locks."
            });

            var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFilename);
            if (File.Exists(xmlPath))
            {
                options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
            }
        });

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        var app = builder.Build();

        // Автоматическая подготовка БД при запуске:
        // 1. Применяет миграции EF Core (создаёт таблицы Wallets и WalletAuditLogs + начальные данные).
        // 2. Включает встроенное расширение PostgreSQL `pageinspect` для чтения сырых 8-килобайтных страниц с диска!
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            try
            {
                await db.Database.MigrateAsync();
                await db.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS pageinspect;");
            }
            catch (Exception ex)
            {
                app.Logger.LogWarning("Не удалось подготовить БД при старте (проверьте, запущен ли Docker): {Message}", ex.Message);
            }
        }

        // =========================================================================
        // 2. НАСТРОЙКА КОНВЕЙЕРА HTTP-ЗАПРОСОВ
        // =========================================================================
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseHttpsRedirection();
        app.UseAuthorization();
        app.MapControllers();

        await app.RunAsync();
    }
}
