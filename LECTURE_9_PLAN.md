# План и сценарий лекции №9 (90 минут) — По готовому коду проекта (на Контроллерах)
**Курс:** Модуль 3. Транзакційна цілісність та конкурентний доступ у PostgreSQL  
**Тема:** Лекція 9. Аномалії конкурентного доступу до БД та архітектура рівнів ізоляції транзакцій  
**Аудитория:** Магистры кибербезопасности (объясняем просто, наглядно, через уязвимости, деньги и реальный продакшен)  
**Формат:** Показ готовой архитектуры и кода -> Рисование схем теории -> Живой запуск экспериментов в Swagger и SQL-консоли

---

## 📂 Карта вашего готового проекта (Что уже реализовано в ветке `lecture-9`)

Весь код разбит по классической архитектуре **ASP.NET Core Controllers**, которую студенты встретят на 90% реальных предприятий. Писать код с нуля на паре не нужно — вы просто открываете готовые файлы по порядку, объясняете что и зачем написано, и нажимаете кнопки в Swagger!

1. **[docker-compose.yml](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/docker-compose.yml)** — конфигурация контейнера с PostgreSQL 17 (порт `5432`, база `cyberbank`, логин `postgres`, пароль `SecretPassword123!`).
2. **[Properties/launchSettings.json](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Properties/launchSettings.json)** — профили запуска веб-сервера: `IIS Express` против «Ракеты» 🚀 (`Kestrel`, профили `http` и `https`).
3. **[TransactionalIntegrity.csproj](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/TransactionalIntegrity.csproj)** — подключённые NuGet-пакеты: `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.Design` и `Dapper`.
4. **[Models/Wallet.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Models/Wallet.cs)** и **[Models/SocAnalyst.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Models/SocAnalyst.cs)** — наши таблицы (Кошельки клиентов банка и Дежурная смена офицеров кибербезопасности SOC).
5. **[Data/AppDbContext.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Data/AppDbContext.cs)** — контекст базы данных EF Core со стартовыми данными (`Alice = 1000$`, `Bob = 500$`, 2 дежурных аналитика `Officer_Max` и `Officer_Kate`).
6. **[Migrations/20261115234324_InitialCreate.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Migrations/20261115234324_InitialCreate.cs)** — готовая миграция EF Core (накатывается автоматически при старте проекта!).
7. **[Program.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Program.cs)** — лаконичная точка входа: подключает БД, авто-миграции, Swagger и контроллеры (`AddControllers()` / `MapControllers()`).
8. **Папка `Controllers/` (Три тематических контроллера):**
   * **[Controllers/StandController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/StandController.cs)** (`/api/stand`) — просмотр таблиц БД (`state`) и сброс к начальному состоянию одной кнопкой (`reset`).
   * **[Controllers/OrmDemoController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/OrmDemoController.cs)** (`/api/orm-demo`) — сравнение **EF Core (LINQ)** и **Dapper**, плюс живой взлом через **SQL-инъекцию (`' OR '1'='1`)**.
   * **[Controllers/IsolationAnomaliesController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs)** (`/api/anomalies`) — 4 живых опыта по аномалиям транзакций (`Non-repeatable Read`, `Phantom Read`, `Double Spend`, `Write Skew`) и механике **SSI (`Serializable` + Retry `40001`)**.
9. **[sql-demos/lecture9_anomalies.sql](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/sql-demos/lecture9_anomalies.sql)** — готовый SQL-скрипт, если вы захотите показать те же самые аномалии в двух параллельных консолях БД.

---

## ⏱ Тайминг лекции (90 минут)

| Время | Блок | Что открываем в Rider и что показываем |
| :--- | :--- | :--- |
| **00:00 – 00:10** | **Блок 1. Окружение и Docker** | Показываем ветку `lecture-9`, открываем `docker-compose.yml`, запускаем PostgreSQL 17. |
| **00:10 – 00:20** | **Блок 2. Веб-серверы (IIS vs Ракета) и Контроллеры** | Открываем `launchSettings.json` и `Program.cs`. Объясняем разницу IIS и Kestrel, HTTP vs HTTPS и зачем нужны Контроллеры. |
| **00:20 – 00:35** | **Блок 3. Npgsql, ORM, Dapper vs EF Core и SQLi** | Открываем `.csproj`, `AppDbContext.cs`, `Migrations/` и `OrmDemoController.cs`. Показываем в Swagger взлом через SQL-инъекцию и защиту в EF Core/Dapper. |
| **00:35 – 00:45** | **Блок 4. Введение в транзакции и Race Conditions** | Зачем безопаснику знать транзакции: уязвимость Double Spend (TOCTOU). База ACID простыми словами. |
| **00:45 – 01:15** | **Блок 5. Классификация аномалий (Теория + Опыты)** | Открываем `IsolationAnomaliesController.cs`. Разбираем Dirty Read, Non-repeatable Read, Phantom Read, Double Spend и Write Skew. Рисуем схемы и запускаем Опыты 1–4 в Swagger. |
| **01:15 – 01:25** | **Блок 6. Механика SSI и обработка `40001` в C#** | Разбираем, как работает Serializable Snapshot Isolation (SSI) и цикл `Retry` в `IsolationAnomaliesController.cs` (строки 236–331). |
| **01:25 – 01:30** | **Блок 7. Итоги и вопросы** | Главные выводы для собеседований и аудита ИБ, анонс Лекции №10 (MVCC, `xmin`/`xmax` и блокировки). |

---

# ЧАСТЬ 1. Знакомство с боевым окружением (00:00 – 00:35)

## Блок 1. Ветка Git и PostgreSQL 17 в Docker (00:00 – 00:10)

### 1.1. Зачем мы создали отдельную ветку `lecture-9` в Git?
* **ЧТО это:** Отдельная изолированная линия разработки в Git (`git checkout -b lecture-9`).
* **ДЛЯ ЧЕГО / ЗАЧЕМ:** На реальной работе в ветке `master` всегда лежит код, который прямо сейчас работает на боевом сервере (на продакшене). Никто не проводит эксперименты в `master` — для каждой новой задачи создаётся отдельная ветка.

### 1.2. Запуск PostgreSQL 17 в Docker
Откройте перед студентами файл **[docker-compose.yml](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/docker-compose.yml)**.

* **ЧТО такое Docker:** Это программа, которая запускает базу данных PostgreSQL 17 в изолированном контейнере («коробке»).
* **ДЛЯ ЧЕГО / ЗАЧЕМ:** 
  1. Если ставить PostgreSQL обычным установщиком на Windows, он пропишется в системные службы, будет постоянно висеть в фоне и есть память.
  2. На продакшене все базы и микросервисы упакованы в контейнеры. С помощью `docker-compose.yml` любой разработчик поднимает точную копию базы одной командой за 2 секунды.

#### Что сделать на экране:
В терминале Rider выполните:
```powershell
docker compose up -d
```
Покажите студентам, что контейнер запустился:
```powershell
docker ps
```

> **Шпаргалка преподавателю (Про ваши бинарники в `C:\Users\Alestln\Downloads\postgresql-17.11-1-windows-x64-binaries`):**
> * Когда работает Docker, он сам скачивает официальный образ `postgres:17`, поэтому локальные бинарники для работы сервера не требуются.
> * Но в вашей папке `Downloads\...\pgsql\bin\psql.exe` лежит консольный клиент `psql.exe`! Вы можете подключаться к контейнеру либо через `docker exec -it pg-lecture9 psql -U postgres -d cyberbank`, либо через вкладку **Database** в Rider, либо через ваш `psql.exe`.
> * **Страховка (План Б):** Если на паре вдруг не запустится Docker Desktop, вы можете запустить локальный сервер PostgreSQL прямо из вашей папки `Downloads` без Docker двумя командами:
>   ```powershell
>   & "C:\Users\Alestln\Downloads\postgresql-17.11-1-windows-x64-binaries\pgsql\bin\initdb.exe" -D C:\pgtemp -U postgres -E UTF8
>   & "C:\Users\Alestln\Downloads\postgresql-17.11-1-windows-x64-binaries\pgsql\bin\pg_ctl.exe" -D C:\pgtemp -l C:\pgtemp\logfile start
>   ```

---

## Блок 2. Веб-серверы (IIS vs «Ракета» 🚀 Kestrel), `launchSettings.json` и Контроллеры (00:10 – 00:20)

Откройте файл **[Properties/launchSettings.json](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Properties/launchSettings.json)** и покажите студентам переключатель запуска проекта в верхнем правом углу Rider (`http`, `https` с иконкой **Ракеты 🚀** и `IIS Express` с иконкой паутины).

### Что рассказываем студентам (ЧТО -> ЗАЧЕМ -> ПРИМЕР):

#### 1. Что такое веб-сервер и зачем он нужен?
* **ЧТО это:** Наш код на C# — это просто бизнес-логика. Чтобы принимать сетевые подключения из браузера по протоколу HTTP/HTTPS, открывать порты и проверять SSL-сертификаты, нужна программа-двигатель — **веб-сервер**.

#### 2. Что такое `IIS` (и `IIS Express` в строках 3–10 и 32–39)?
* **ЧТО это:** **IIS (Internet Information Services)** — это старый монолитный веб-сервер от Microsoft, встроенный в Windows.
* **ПОЧЕМУ от него ушли:** Раньше (до 2016 года, во времена старого `.NET Framework`) C#-проекты умели работать **только на Windows** и **только внутри IIS**. Но серверы на Windows дорогие, тяжёлые и не помещаются в лёгкие Linux-контейнеры Docker. Поэтому профиль `IIS Express` сегодня — это наследие прошлого.

#### 3. Что такое иконка «Ракеты» 🚀 (Веб-сервер Kestrel, строки 12–31)?
* **ЧТО это:** Когда в профиле написано `"commandName": "Project"`, Rider рисует **Ракету 🚀**. Это значит, что запускается встроенный в современный .NET кроссплатформенный веб-сервер **Kestrel**.
* **ДЛЯ ЧЕГО / ЗАЧЕМ:** Он лёгкий, работает и на Windows, и на Linux внутри Docker, и выдерживает миллионы запросов в секунду.

#### 4. Почему мы выбираем профиль `https` (`https://localhost:7172;http://localhost:5035`)?
* В профиле `http` данные передаются открытым текстом (любой перехватчик трафика в сети увидит пароли и суммы переводов).
* В профиле `https` указаны **сразу два адреса**: шифрованный порт `7172` и обычный `5035`.
* Зачем оба? Если клиент по ошибке обратился на незащищённый `http://localhost:5035`, в файле `Program.cs` (строка 67) срабатывает `app.UseHttpsRedirection()`, который автоматически перебрасывает браузер на защищённый `https://localhost:7172`!

#### 5. Что такое Контроллеры (`Controllers/`)?
Откройте **[Program.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Program.cs)** и **[Controllers/StandController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/StandController.cs)**:
* **ЧТО это:** Контроллер — это класс-диспетчер (наследуется от `ControllerBase`), который принимает HTTP-запросы по определённому адресу (например, `[Route("api/stand")]`).
* **ЗАЧЕМ:** Чтобы не сваливать весь код приложения в один гигантский файл `Program.cs`. В реальных проектах каждая предметная область лежит в своём контроллере.
* **Как туда попадает база данных:** Через конструктор (`public StandController(AppDbContext db)`) — этот механизм называется **Dependency Injection (Внедрение зависимостей)**.

---

## Блок 3. Драйвер Npgsql, ORM, битва Dapper vs EF Core и SQL-инъекции (00:20 – 00:35)

### 3.1. Открываем **[TransactionalIntegrity.csproj](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/TransactionalIntegrity.csproj)** (строки 11–20)
Показываем студентам 3 главных пакета:
1. **`Npgsql`** — это низкоуровневый сетевой драйвер. Он умеет открывать порт `5432` и общаться с PostgreSQL на его внутреннем бинарном языке.
2. **`Npgsql.EntityFrameworkCore.PostgreSQL`** — полноценная ORM **Entity Framework Core**.
3. **`Dapper`** — микро-ORM.

### 3.2. Что такое ORM и чем отличаются Dapper и EF Core?
Откройте контроллер **[Controllers/OrmDemoController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/OrmDemoController.cs)**.

* **ЧТО такое ORM (Object-Relational Mapping):** База данных хранит данные в виде **плоских таблиц**, а C# работает с **объектами и классами**. ORM — это автоматический переводчик между таблицами БД и классами C#.

#### Сравнение Dapper и EF Core на примере методов `SearchViaEfCore` и `SearchViaDapper`:

| Критерий | **Dapper** ([OrmDemoController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/OrmDemoController.cs#L53-L79)) | **EF Core** ([OrmDemoController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/OrmDemoController.cs#L28-L50)) |
| :--- | :--- | :--- |
| **Как пишем запросы** | Пишем сырой текст `SELECT "Id", "OwnerName"...` руками в строке C#. | Пишем C#-код через LINQ: `_db.Wallets.Where(w => w.OwnerName == ownerName)`. |
| **Плюсы** | Максимальная скорость выполнения, полный ручной контроль над сложным SQL. | Компилятор проверяет названия всех колонок (нельзя опечататься!), есть авто-миграции и отслеживание изменений (`ChangeTracker`). |
| **Где применяется на проде?** | В **10–15% случаев**: тяжёлые аналитические отчёты, дашборды, запросы на 100 строк с десятью `JOIN`. | В **85–90% случаев**: вся основная бизнес-логика банков, магазинов, создание/обновление данных, управление транзакциями. |

### 3.3. 🔐 Почему безопасники любят EF Core: демонстрация SQL-инъекции (SQLi)
Покажите студентам 3-й метод в **[Controllers/OrmDemoController.cs (строки 81–108)](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/OrmDemoController.cs#L81-L108)** (`SearchVulnerableToSqlInjection`).

**Объяснение для студентов:**
* Когда программист ленится и склеивает строку SQL с вводом пользователя:
  ```csharp
  string rawSql = $"SELECT * FROM \"Wallets\" WHERE \"OwnerName\" = '{unsafeUserInput}'";
  ```
* Если обычный пользователь введёт `Alice`, запрос будет штатным:
  `SELECT * FROM "Wallets" WHERE "OwnerName" = 'Alice'`
* Но если пентестер/хакер введёт:
  ```text
  Alice' OR '1'='1
  ```
  Запрос в базе превратится в:
  ```sql
  SELECT * FROM "Wallets" WHERE "OwnerName" = 'Alice' OR '1'='1'
  ```
  Условие `'1'='1'` всегда истинно! База данных сливает хакеру **все кошельки всех клиентов банка**!
* **Почему в EF Core (LINQ) это невозможно?**
  В методе `SearchViaEfCore` (`_db.Wallets.Where(w => w.OwnerName == ownerName)`) EF Core **никогда не склеивает строки**. Он отправляет команду и параметр раздельно (`WHERE "OwnerName" = @p0`). Для PostgreSQL строка `' OR '1'='1` внутри параметра `@p0` — это просто текст имени, а не команда SQL!

### 3.4. Что такое Миграции EF Core?
Покажите студентам файлы:
* **[Models/Wallet.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Models/Wallet.cs)** и **[Models/SocAnalyst.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Models/SocAnalyst.cs)**
* **[Data/AppDbContext.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Data/AppDbContext.cs)**
* **[Migrations/20261115234324_InitialCreate.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Migrations/20261115234324_InitialCreate.cs)**

**Что сказать студентам:**
* На реальном продакшене никто не создаёт таблицы мышкой через pgAdmin. Почему? Потому что если у вас 10 серверов и 5 программистов, ручные изменения невозможно синхронизировать.
* Вместо этого мы описываем C#-классы `Wallet` и `SocAnalyst`, регистрируем их в `AppDbContext` и выполняем команду `dotnet ef migrations add InitialCreate`.
* EF Core сам создаёт файл миграции (`20261115234324_InitialCreate.cs`), где в методе `Up()` описано создание таблиц и заполнение начальных данных (`InsertData`), а в методе `Down()` — как откатить изменения назад.
* А в `Program.cs` (строки 44–56) написано `await db.Database.MigrateAsync()`, поэтому **при самом первом запуске нашего приложения оно само создаст все таблицы в PostgreSQL!**

### 🚀 Живой запуск №1 (Показываем `StandController` и `OrmDemoController` в Swagger!):
1. Нажмите зелёную кнопку **Run** на профиле **`https` (Ракета 🚀)** в Rider.
2. В открывшемся Swagger (`https://localhost:7172/swagger`):
   * В разделе **Stand** запустите **`GET /api/stand/state`** — покажите, что миграция автоматически создала таблицы: у `Alice` 1000$, у `Bob` 500$, а на дежурстве SOC стоят `Officer_Max` и `Officer_Kate`.
   * В разделе **OrmDemo** запустите **`GET /api/orm-demo/ef-core`** (и посмотрите в консоль Rider — там виден сгенерированный параметризованный SQL!).
   * Запустите **`GET /api/orm-demo/sql-injection-vulnerable`** (там уже по умолчанию подставлена строка `Alice' OR '1'='1`!). Нажмите **Execute** и покажите студентам, что сервер слил **и кошелёк Alice, и чужой кошелёк Bob**!
   * Скопируйте `Alice' OR '1'='1` в безопасный **`GET /api/orm-demo/ef-core`** — он вернёт пустой список `[]`, атака отбита!

---

# ЧАСТЬ 2. Лекция №9: Аномалии конкурентного доступа и уровни изоляции (00:35 – 01:25)

## Блок 4. Зачем безопаснику знать транзакции? ACID и уязвимость Race Condition (00:35 – 00:45)

### Вступление для кибербезопасников:
> «Почему тема уровней изоляции транзакций критична для безопасников?  
> Представьте, что у вас на счету криптобиржи лежит **1000$**. Вы пишете скрипт, который в одну и ту же миллисекунду отправляет **два параллельных запроса на вывод 800$**.  
> Если разработчик оставил стандартный уровень изоляции базы данных и неправильно написал транзакцию, оба запроса одновременно прочитают с базы `Баланс = 1000$`, оба пройдут проверку `1000 >= 800`, и биржа выплатит вам **1600$**!  
> В кибербезопасности этот класс уязвимостей называется **Race Condition (Состояние гонки / TOCTOU — Time-of-Check to Time-of-Use)** или **Double Spend (Двойное списание)**».

### Что такое транзакция и ACID (простыми словами):
**Транзакция** — это упаковка из нескольких SQL-операций по принципу «всё или ничего».
* **A — Atomicity (Атомарность):** Либо выполняются все шаги перевода денег, либо при любой ошибке всё откатывается назад (`ROLLBACK`).
* **C — Consistency (Согласованность):** База переходит только из одного правильного состояния в другое (никаких нарушений ограничений таблиц).
* **I — Isolation (Изолированность — главная тема лекции!):** Параллельные транзакции не должны портить данные друг другу.
* **D — Durability (Долговечность):** Если база сказала `COMMIT`, то даже при отключении электричества через миллисекунду данные сохранятся на диске.

---

## Блок 5. Классификация аномалий и уровни изоляции (Рисуем + Запускаем `IsolationAnomaliesController`!) (00:45 – 01:15)

Откройте в Rider файл **[Controllers/IsolationAnomaliesController.cs](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs)**.  
В браузере откройте **две вкладки со Swagger (`https://localhost:7172/swagger`) рядом друг с другом**:
* Левая вкладка — **Вкладка 1 (Первая транзакция)**
* Правая вкладка — **Вкладка 2 (Параллельная транзакция / Хакер)**

---

### 1. Dirty Read (Грязное чтение)

* **ЧТО это:** Транзакция 1 читает данные, которые изменила Транзакция 2, но Транзакция 2 **ещё не нажала `COMMIT`** (а потом нажала `ROLLBACK` и отменила изменения).
* **ПРИМЕР:** Хакер инициировал перевод на 1 000 000$, магазин прочитал этот незакоммиченный баланс и выдал товар, а транзакция хакера откатилась (`ROLLBACK`).
* **Главный факт про PostgreSQL:**
  В стандарте SQL есть уровень `READ UNCOMMITTED`, где разрешено грязное чтение. **Но в PostgreSQL Dirty Read НЕВОЗМОЖЕН физически!** Даже если вы включите `READ UNCOMMITTED`, PostgreSQL всё равно работает как `READ COMMITTED`, потому что никогда не показывает чужие черновики до `COMMIT`. *(При желании можно показать Опыт 1 в [lecture9_anomalies.sql](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/sql-demos/lecture9_anomalies.sql#L24-L41)).*

---

### 2. Non-repeatable Read (Неповторяющееся чтение)
Показываем метод `DemoNonRepeatableRead` в **[IsolationAnomaliesController.cs (строки 38–78)](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs#L38-L78)**.

* **ЧТО это:** Наша транзакция читает одну и ту же строку (баланс `Alice`) два раза подряд. Но между первым и вторым чтением параллельная транзакция изменила (`UPDATE`) баланс `Alice` и сделала `COMMIT`. В результате внутри одной нашей транзакции один и тот же `SELECT` вернул два разных числа!
* **ПОЧЕМУ так происходит:** На уровне по умолчанию **`READ COMMITTED`** каждый отдельный `SELECT` внутри транзакции видит все новые коммиты, которые произошли секунду назад.
* **КАК ЛЕЧИТСЯ:** Переходом на уровень **`REPEATABLE READ`**. На этом уровне PostgreSQL делает единый «фотоснимок» (Snapshot) базы в начале транзакции и замораживает время до самого конца транзакции.

#### Схема для доски:
```mermaid
sequenceDiagram
    participant T1 as Вкладка 1 (Наша транзакция)
    participant DB as PostgreSQL (Alice = 1000$)
    participant T2 as Вкладка 2 (Параллельный UPDATE)

    T1->>DB: BEGIN;
    T1->>DB: Чтение №1 (SELECT Balance) -> 1000$
    Note over T1: Ждём 7 секунд (Task.Delay)...
    T2->>DB: UPDATE Balance = 200$; COMMIT;
    T1->>DB: Чтение №2 (SELECT Balance в той же транзакции!)
    Note over T1,DB: ReadCommitted вернёт 200$ (Аномалия!)<br/>RepeatableRead вернёт 1000$ (Защищено снимком!)
```

#### 🚀 Показываем Опыт 1 вживую в 2 вкладках Swagger:
1. **Сначала ловим аномалию (`ReadCommitted`):**
   * В **Вкладке 1** открываем `GET /api/anomalies/1-non-repeatable-read`, оставляем `useRepeatableRead = false`, жмём **Execute**.
   * Пока запрос ждёт 7 секунд, переключаемся во **Вкладку 2**, открываем `POST /api/anomalies/1-helper-change-alice-balance` (`newBalance = 200`), жмём **Execute**.
   * Возвращаемся во **Вкладку 1** и смотрим ответ:
     * `"firstReadBalance": 1000`
     * `"secondReadBalance": 200`
     * `"anomalyDetected": true` (`❌ АНОМАЛИЯ NON-REPEATABLE READ!`)
2. **Сбрасываем стенд:** жмём `POST /api/stand/reset` (возвращает `Alice = 1000$`).
3. **Теперь включаем защиту (`RepeatableRead`):**
   * В **Вкладке 1** ставим `useRepeatableRead = true`, жмём **Execute**.
   * Во **Вкладке 2** снова меняем баланс на `200` через `1-helper-change-alice-balance`.
   * Смотрим ответ во **Вкладку 1**:
     * `"firstReadBalance": 1000`
     * `"secondReadBalance": 1000`
     * `"anomalyDetected": false` (`✅ ЗАЩИЩЕНО!`)
4. Нажмите `POST /api/stand/reset` перед следующим опытом!

---

### 3. Phantom Read (Фантомное чтение)
Показываем метод `DemoPhantomRead` в **[IsolationAnomaliesController.cs (строки 107–151)](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs#L107-L151)**.

* **ЧТО это и в чём отличие от Non-repeatable Read (любимый вопрос с собеседований!):**
  * **Non-repeatable Read** — изменилась **существующая строка** (`UPDATE`).
  * **Phantom Read** — мы запрашивали список строк по условию (`WHERE IsVip = true`), а параллельная транзакция **вставила новую строку (`INSERT`)**. При повторном `SELECT` из воздуха появилась новая строка-призрак (фантом)!
* **Главный сюрприз PostgreSQL:**
  По бумажному стандарту SQL уровень `REPEATABLE READ` **НЕ защищает** от фантомов. Но в PostgreSQL `REPEATABLE READ` построен на снимках (Snapshot Isolation), поэтому **в PostgreSQL `REPEATABLE READ` защищает даже от фантомных строк!**

#### 🚀 Показываем Опыт 2 вживую в 2 вкладках Swagger:
1. В **Вкладке 1** запускаем `GET /api/anomalies/2-phantom-read` с `useRepeatableRead = false` (`ReadCommitted`).
2. Пока идут 7 секунд, во **Вкладке 2** запускаем `POST /api/anomalies/2-helper-insert-vip-phantom` (`phantomOwnerName = Hacker_Eve`).
3. Во **Вкладке 1** видим: при первом чтении был 1 VIP (`Alice`), при втором чтении стало 2 VIP (`Alice, Hacker_Eve`) — **поймали Phantom Read!**
4. Жмём `POST /api/stand/reset` и повторяем с `useRepeatableRead = true` — фантом `Hacker_Eve` больше не проникает внутрь нашей транзакции!

---

### 4. Взлом банка через Double Spend (`ReadCommitted` vs `RepeatableRead`)
Показываем метод `DemoDoubleSpendWithdraw` в **[IsolationAnomaliesController.cs (строки 181–244)](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs#L181-L244)**.

#### 🚀 Показываем Опыт 3 в 2 вкладках Swagger:
1. Жмём `POST /api/stand/reset` (у `Alice` ровно `1000$`).
2. **Взлом на `ReadCommitted`:**
   * В обеих вкладках открываем `POST /api/anomalies/3-double-spend-withdraw`.
   * Оставляем `amount = 800`, `useRepeatableRead = false`.
   * Жмём **Execute** во Вкладке 1 и тут же во Вкладке 2!
   * Через 5 секунд обе вкладки пишут: `"Перевод выполнен!"`, а остаток на счёте стал **`-600$`** (`🚨 КРИТИЧЕСКАЯ УЯЗВИМОСТЬ DOUBLE SPEND!`). Мы вывели 1600$ при балансе 1000$!
3. **Защита на `RepeatableRead`:**
   * Жмём `POST /api/stand/reset` (у `Alice` снова `1000$`).
   * В обеих вкладках ставим `amount = 800`, `useRepeatableRead = true`.
   * Жмём **Execute** в обеих вкладках.
   * Первая вкладка списывает 800$ (остаток 200$), а вторая вкладка получает от PostgreSQL автоматический отлуп с кодом **`40001`** (`🛡️ АТАКА DOUBLE SPEND ОТБИТА БАЗОЙ ДАННЫХ: could not serialize access due to concurrent update`)!

---

### 5. Serialization Anomaly (Write Skew / Асимметрия записи) — Зачем нужен уровень `SERIALIZABLE`?
Показываем метод `DemoWriteSkewSocDuty` в **[IsolationAnomaliesController.cs (строки 258–347)](file:///c:/Users/Alestln/RiderProjects/TransactionalIntegrity/TransactionalIntegrity/Controllers/IsolationAnomaliesController.cs#L258-L347)**.

**Задайте студентам главный вопрос лекции:**
> «Смотрите: `RepeatableRead` в PostgreSQL защитил нас и от Non-repeatable Read, и от Phantom Read, и даже от Double Spend! Почему? Потому что в Double Spend обе транзакции пытались изменить **одну и ту же строку** (кошелёк Алисы).  
> А что, если две транзакции проверяют **общее условие безопасности**, но меняют **РАЗНЫЕ строки**?!»

#### Пример из кибербезопасности: Дежурство в SOC (Security Operations Center)
* **Правило безопасности:** На смене всегда должен оставаться **минимум 1 дежурный аналитик** (`COUNT(*) WHERE IsOnDuty = true >= 1`).
* Сейчас на смене **2 человека**: `Officer_Max` (строка №1) и `Officer_Kate` (строка №2).
* Оба одновременно нажимают кнопку «Уйти со смены».
* Транзакция Макса проверяет: на смене 2 человека (значит, Катя остаётся, можно уходить!) и меняет **строку №1**.
* Транзакция Кати проверяет: на смене 2 человека (значит, Макс остаётся, можно уходить!) и меняет **строку №2**.
* Так как они трогают **разные строки**, уровень `RepeatableRead` **не видит конфликта** и пропускает оба коммита! В итоге на смене остаётся **0 человек**! Это и называется **Serialization Anomaly (Write Skew)**.

#### Сводная таблица: Стандарт SQL vs Реальность в PostgreSQL 17 (Показать студентам!)

| Уровень изоляции | Dirty Read | Non-Repeatable Read | Phantom Read | Serialization Anomaly (Write Skew) |
| :--- | :---: | :---: | :---: | :---: |
| **Read Uncommitted** *(Стандарт SQL)* | ❌ Возможен | ❌ Возможен | ❌ Возможен | ❌ Возможна |
| **Read Uncommitted** *(в PostgreSQL)* | ✅ **Невозможен!** | ❌ Возможен | ❌ Возможен | ❌ Возможна |
| **Read Committed** *(По умолчанию в PG)* | ✅ Невозможен | ❌ Возможен | ❌ Возможен | ❌ Возможна |
| **Repeatable Read** *(Стандарт SQL)* | ✅ Невозможен | ✅ Невозможен | ❌ Возможен | ❌ Возможна |
| **Repeatable Read** *(в PostgreSQL)* | ✅ Невозможен | ✅ Невозможен | ✅ **Невозможен!** | ❌ **Возможна!** *(Write Skew)* |
| **Serializable** *(в PostgreSQL — SSI)* | ✅ Невозможен | ✅ Невозможен | ✅ Невозможен | ✅ **Невозможна!** |

---

## Блок 6. Механика Serializable Snapshot Isolation (SSI) и Retry в C# (01:15 – 01:25)

### Как работает алгоритм SSI в PostgreSQL:
1. Старые базы данных на уровне `SERIALIZABLE` просто блокировали всю таблицу целиком при чтении (двухфазные блокировки 2PL). Из-за этого база начинала жутко тормозить.
2. В PostgreSQL работает умный алгоритм **SSI (Serializable Snapshot Isolation)**:
   * При чтении никто никого не блокирует!
   * Но в оперативной памяти PostgreSQL ставит лёгкие метки чтения — **SIREAD locks (предикатные метки)**.
   * База видит: *«Транзакция Макса прочитала таблицу аналитиков, а потом Катя изменила эту таблицу. И одновременно Катя прочитала таблицу аналитиков, а Макс изменил её»*.
   * Образуется **цикл зависимостей чтение-запись (`rw-antidependency cycle`)**.
   * Как только второй участник делает `COMMIT`, PostgreSQL разрывает этот порочный круг и выбрасывает ошибку **`40001`** (`could not serialize access due to read/write dependencies among transactions`)!

### 🚀 Финальный живой опыт №4 в 2 вкладках Swagger (`POST /api/anomalies/4-write-skew-soc-duty`):

1. **Сценарий А: Взламываем смену SOC на уровне `RepeatableRead`:**
   * Жмём `POST /api/stand/reset` (оба офицера на смене).
   * **Вкладка 1:** `analystName = Officer_Max`, `useSerializable = false`, `enableRetryOn40001 = false`.
   * **Вкладка 2:** `analystName = Officer_Kate`, `useSerializable = false`, `enableRetryOn40001 = false`.
   * Жмём **Execute** в обеих вкладках!
   * Через 6 секунд **оба запроса успешны**, а во второй вкладке загорается тревога:
     `"remainingAnalystsOnDuty": 0`, `"securityAlert": "🚨 ПРОИЗОШЛА АНОМАЛИЯ СЕРИАЛИЗАЦИИ (WRITE SKEW)! Оба аналитика ушли одновременно, на смене 0 человек!"`

2. **Сценарий Б: Включаем `Serializable` (SSI) и видим перехват ошибки `40001`:**
   * Жмём `POST /api/stand/reset`.
   * В обеих вкладках ставим `useSerializable = true`, `enableRetryOn40001 = false` (`Officer_Max` и `Officer_Kate`).
   * Жмём **Execute** в обеих вкладках!
   * Макс уходит со смены (`200 OK`), а Катя получает `409 Conflict`:
     `"status": "🛡️ СРАБОТАЛА ЗАЩИТА SSI (Serializable Snapshot Isolation)!"`, `"postgresErrorCode": "40001"`.

3. **Сценарий В: Как делают на реальном продакшене (`useSerializable = true` + `enableRetryOn40001 = true`):**
   * Жмём `POST /api/stand/reset`.
   * В обеих вкладках ставим `useSerializable = true`, `enableRetryOn40001 = true`.
   * Жмём **Execute** в обеих вкладках!
   * Макс уходит с попытки №1, а запрос Кати ловит `40001`, **сам прозрачно перезапускается на попытку №2**, видит, что на смене остался всего 1 человек, и культурно возвращает `400 Bad Request`:
     `"status": "🚫 ОТКАЗ СИСТЕМЫ БЕЗОПАСНОСТИ SOC!"`, `"attempt": 2`, `"explanation": "Аналитику Officer_Kate запрещено покидать пост! На смене остался всего 1 дежурный"`.

---

## Блок 7. Итоги лекции (01:25 – 01:30)

1. **Kestrel («Ракета» 🚀)** — современный кроссплатформенный веб-сервер .NET, пришедший на смену привязанному к Windows серверу IIS.
2. **EF Core vs Dapper:** EF Core закрывает 85–90% задач бизнеса, даёт миграции и защищает от **SQL-инъекций** за счёт автоматической параметризации LINQ-запросов. Dapper нужен для точечных сверхбыстрых SQL-запросов.
3. **Уровни изоляции в PostgreSQL:**
   * `READ COMMITTED` (по умолчанию) защищает только от `Dirty Read`, но пропускает `Non-repeatable Read`, `Phantom Read` и уязвим к атакам `Double Spend`.
   * `REPEATABLE READ` в PostgreSQL мощнее стандарта SQL: за счёт снимков (Snapshot) он защищает и от `Non-repeatable Read`, и от `Phantom Read`, и от перезаписи одной и той же строки, но уязвим к `Write Skew` (когда проверяем общее условие, а меняем разные строки).
   * `SERIALIZABLE` (механика **SSI**) защищает от всех аномалий с помощью `SIREAD`-меток без блокировки чтения, но требует в C#-коде цикла `Retry` при ошибке `40001`.
