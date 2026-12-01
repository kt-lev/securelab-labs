# Власна карта source-to-sink

Поле: Incident.Description. Стан: vulnerable `a45c08f` (scaffold lab-05-start-v1 поверх v0.4.0), fixed `8afcf4c`. Вхід: Alice (Reporter) через `/auth-lab.html`, запис `3c5d01b9-9f73-4fd4-8853-d38cec0f6a05` з канонічним marker з `resources/lab05-marker.txt`; глядач — Morgan (Analyst).

## Потік 1 — Incident.Description

| Крок | Файл та функція/DTO | Конкретне поле/значення | Доказ і довіра |
|---|---|---|---|
| Source | `Client/browser-lab.html`, форма `#edit`, `<textarea name="description">` | текст, який ввела Alice (marker) | контрольоване користувачем; `required` у HTML не є межею довіри |
| Request | `Client/browser-lab.js`, обробник `submit` → `fetch("/api/incidents", { method: "POST" })`; `JSON.stringify({ title, description, severity, occurredAtUtc })` | JSON field `description` | Network: `POST /api/incidents` 201, Payload `description` = marker; контрольоване користувачем |
| Validation/mapping | `Scaffolding/Lab02Endpoints.cs`, `MapPost("/api/incidents")`, `CreateIncidentRequest.Description` → обов'язковість, довжина ≤ 4000, `Trim()` → `Incident.Description`; власник із principal (ЛР3) | marker не змінено (немає пробілів на краях) | validation обмежує бізнес-формат і довжину; значення **не стає trusted** і HTML-кодування тут не виконується (і не має виконуватися) |
| Storage | `Data/Entities/Incident.cs` → PostgreSQL, таблиця incidents, колонка `description` (`SecureLabDbContext`, `HasMaxLength(4000)`) | той самий Unicode-рядок | збережене значення користувача; зберігання не змінює походження |
| Response | `Application/Incidents/IncidentQueries.cs`, `GetDetailsAsync` → `IncidentDetailsResponse.Description` (`Presentation/Contracts/IncidentResponses.cs`); `GET /api/incidents/{id}` | JSON field `description` (лапки записано як `\"` — це JSON-escape, а не зміна даних) | Network: GET 200, Response; авторизація ЛР4 перевіряє право на ресурс, а не безпечність для DOM; JSON escape не захищає HTML sink |
| Client transform | `Client/browser-lab.js`, `load()`: `current = await response.json()` → `current.description` | без перетворень | недовірене значення з API |
| Sink/context (до fix) | `browser-lab.js`, `load()`: `document.querySelector("#description").innerHTML = current.description` | `<div id="description">` | **небезпечно**: HTML parser створює `<img>`, `onerror` виконується як JavaScript (контекст HTML/code) |
| Sink/context (після fix) | `browser-lab.js`, `load()` → `setText(document.querySelector("#description"), current.description)` → `element.textContent = value` | `<div id="description">` з одним text node | **безпечно**: контекст текстового вузла, HTML parser не викликається |

Додатково (не sink XSS): `document.querySelector("#edit").elements.description.value = current.description` — властивість `value` textarea, контекст тексту поля форми, розмітка не розбирається.

## Потік 2 — IncidentComment.Text (Добре / Відмінно)

| Крок | Файл та функція/DTO | Конкретне поле/значення | Доказ і довіра |
|---|---|---|---|
| Source | `Data/DbSeeder.cs`, `SeedAsync`, константа `Lab05Marker`, коментар `30000000-0000-0000-0000-000000000005` (автор Morgan, `IsInternal = false`) | канонічний marker | у стенді — синтетичний seed; у продукті — будь-який автор коментаря, тобто контрольоване користувачем |
| Request | `GET /api/incidents/20000000-0000-0000-0000-000000000001` | body відсутнє, Guid обирає запис | Network GET 200 |
| Validation/mapping | endpoint створення коментаря в API відсутній; значення потрапляє лише через seed | — | довіри не додає |
| Storage | `IncidentComment.Text` → PostgreSQL, колонка `text` (`HasMaxLength(2000)`) | той самий рядок | збережене значення користувача |
| Response | `IncidentQueries.GetDetailsAsync`: `incident.Comments.Where(!IsInternal)` → `IncidentCommentResponse.Text` | JSON `comments[].text` | недовірене для відображення |
| Client transform | `browser-lab.js`, `load()`: `current.comments ?? []` | без перетворень | — |
| Sink/context (до fix) | `browser-lab.js`, цикл `for (const comment of current.comments ?? [])`: `paragraph.innerHTML = comment.text` | `<p>` у `<div id="comments">` | **небезпечно**: HTML/code context |
| Sink/context (після fix) | `browser-lab.js`, `load()`: `(current.comments ?? []).map(comment => createTextElement("p", comment.text))` → `#comments.replaceChildren(...)` | `<p>` з text node | **безпечно**; повторний render замінює вузли без дублювання |

## Інвентаризація DOM sinks (власний клієнт `src/SecureLab.Api/Client/`)

| Файл / функція → місце | Дані | Категорія даних | Контекст | Рішення |
|---|---|---|---|---|
| `browser-lab.js` `load()` → `#description` | `current.description` | збережене значення користувача | до fix: HTML parser (`innerHTML`) | замінено на `setText` (`textContent`) |
| `browser-lab.js` `load()` → `#comments > p` | `comment.text` | збережене значення користувача | до fix: HTML parser (`innerHTML`) | замінено на `createTextElement` + `replaceChildren` |
| `browser-lab.js` `load()` → `#title` | `current.title` | збережене значення користувача | `textContent` уже в scaffold | безпечно; переведено на той самий helper |
| `browser-lab.js` `load()`, `submit` → `#status` | `response.status` | server-generated (число) | `textContent` | безпечно |
| `browser-lab.js` → `#edit.elements.description.value` | `current.description` | збережене значення користувача | властивість `value` | безпечно, не HTML |
| `app.js` `createTextElement` | title, status, description, коментарі на `/` | збережене значення користувача / server-generated | `textContent` | безпечно (зразок helper) |
| `auth-lab.js` | статуси/повідомлення входу | server-generated | `textContent` (пошук `innerHTML`/`insertAdjacentHTML`/`outerHTML`/`eval`/`new Function`/`.href`/`.src` у `app.js`, `auth-lab.js` — 0 збігів) | безпечно |
| `demonstrations/cors-probe/probe.js` → `#result` | `response.status`, `response.text()` | відповідь API іншого origin | `textContent` | безпечно (навчальний стенд) |

Сторонніх бібліотек у клієнтському flow немає; Scalar (`/scalar`) — сторонній UI лише в Development, поза досліджуваним flow (див. залишковий ризик у звіті).

## Поглиблена перевірка (Відмінно)

`tests/browser/description-dom.js` перевіряє фактичний DOM: `#description.textContent === description` і `childElementCount === 0`; кожен `#comments > p` дорівнює `comments[i].text` без дочірніх елементів; два послідовні `load()` не дублюють коментарі; атрибут marker відсутній. `tests/browser/positive-render.js` створює записи з апострофом/лапками, `5 < 7 і 9 > 3`, `Київ — Ω`, `<b>жирний</b> текст`, 4000 символів і перевіряє незмінність у API та текстове відображення. Результати: FAIL на `a45c08f`, PASS на `8afcf4c` (див. docs/browser-security-evidence.md).
