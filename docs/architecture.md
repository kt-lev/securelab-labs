# Карта архітектури

Карта описує систему SecureLab (baseline 2-A «Трекер інцидентів») після ЛР 1.
Основний маршрут розширення: підсумок інцидентів за severity.

## Компоненти

| Компонент | Розташування | Відповідальність |
|---|---|---|
| Browser client | `src/SecureLab.Api/Client/` | Надсилає HTTP-запити, безпечно показує відповідь через DOM API |
| Presentation | `src/SecureLab.Api/Presentation/` | Описує endpoints, читає зовнішні параметри, формує HTTP-відповідь |
| Application | `src/SecureLab.Api/Application/` | Виконує сценарії отримання списку, деталей і підсумку інцидентів |
| Data | `src/SecureLab.Api/Data/` | Відображає C#-сутності на PostgreSQL через EF Core/Npgsql |
| PostgreSQL | `infra/compose.yaml` | Зберігає навчальні дані у локальному контейнері |

## Вибраний маршрут: підсумок за severity

`GET /api/incidents/severity-summary` (без тіла запиту й без параметрів).

```text
кнопка #severity-summary-button у Client/index.html
  → loadSeveritySummary у Client/app.js → apiFetch
  → GET /api/incidents/severity-summary
  → IncidentEndpoints.GetSeveritySummaryAsync (Presentation/Endpoints/IncidentEndpoints.cs)
  → IncidentQueries.GetSeveritySummaryAsync (Application/Incidents/IncidentQueries.cs)
  → SecureLabDbContext.Incidents (Data/SecureLabDbContext.cs) → таблиця incidents
  → IncidentSeveritySummaryResponse (Presentation/Contracts/IncidentResponses.cs) як JSON
  → textContent у списку #severity-summary-list (Client/app.js)
```

Контракт відповіді: `200 OK`, `application/json`, масив елементів з полями `severity`
(рядок) і `count` (число). На відновленому seed: Low = 1, Medium = 1, High = 1,
Critical відсутній.

- **Нульові групи:** повертаються лише ті рівні, що є в даних (`GroupBy` не створює
  порожніх груп); порожня таблиця дала б `[]`.
- **Порядок:** за порядком значень `IncidentSeverity` (Low, Medium, High, Critical).
  Severity зберігається в БД як текст, тому сортування в SQL було б алфавітним, і
  впорядкування виконується після `ToListAsync`. Агрегація (`GROUP BY`, `COUNT`)
  виконується в PostgreSQL: це видно в журналі API (`Executed DbCommand`).

Готовий маршрут деталей `GET /api/incidents/{id}` працює за тим самим ланцюжком
(`GetDetailsAsync` у endpoint і query) і повертає 404 у форматі Problem Details,
якщо запис не знайдено.

## Межі довіри

| Межа | Дані, що її перетинають | Чому даним ще не можна довіряти | Де перевіряємо або обмежуємо |
|---|---|---|---|
| Користувач → Browser client | вибір статусу у формі, натискання кнопок | Користувач контролює введення; приховані чи відключені елементи UI нічого не гарантують | UI лише формує запит; рішення ухвалює сервер |
| Browser client → API | method, URL, заголовки (для деталей ще й `id` у шляху) | Будь-який HTTP-клієнт може повторити або змінити запит поза UI | Маршрут `{id:guid}` для деталей (лише формат); 404 для відсутнього запису; summary-маршрут не приймає вхідних значень |
| API → PostgreSQL | запит `GROUP BY`/`COUNT` без значень від користувача | Дані в запит потрапляють лише через код сервера, а не з тіла запиту | LINQ/EF Core замість SQL-рядків; `AsNoTracking` (запит лише читає) |
| PostgreSQL → API → DOM | `severity`, `count` (для деталей також текст опису й коментарі) | У БД може зберігатися раніше введений недовірений текст, наприклад `<script>` | Response DTO лише з потрібними полями; вивід через `textContent` / `createTextNode`, без перетворення на HTML |

## Конфігураційні входи

- `global.json` — версія .NET SDK;
- `src/SecureLab.Api/appsettings*.json` — режим міграцій і локальний connection string;
- `infra/compose.yaml` — версія PostgreSQL, порт і локальні навчальні облікові дані;
- змінна середовища `ConnectionStrings__SecureLab` — безпечний спосіб перевизначити
  connection string поза репозиторієм.

Реальні значення в документі не наводяться.

## Повернення до відомого seed-стану

1. Зупинити API (Ctrl+C).
2. Виконати з кореня проєкту: `dotnet run --no-build --project src/SecureLab.Api -- --reset-database`
   (без `--no-build`, якщо код змінювався після останньої збірки).
3. Команда очищує лише відомі навчальні таблиці й повторно заповнює їх seed-значеннями;
   її не можна спрямовувати на цінну або невідому БД.
4. Запустити API і перевірити `GET /api/incidents`: очікуються три інциденти.