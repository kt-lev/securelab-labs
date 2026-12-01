# Докази безпеки браузера (DEL-01)

Рівень: **добрий («Добре»)**, накопичувально з достатнім. Додатково — автоматичний DOM-тест. Спільний сценарій 2-A. Паролів, значень cookie/token і export browser storage файл не містить.

## Стенд і Git-стан (Для всіх)

ОС: Windows, PowerShell; браузер: Google Chrome 158; контрольний сеанс Bob — Microsoft Edge InPrivate. API і штатний клієнт: `http://localhost:5080` (Development, профіль `http`); probes: `http://localhost:4173` (дозволений), `http://localhost:4174` (контрольний).

Receipt `.scaffolds/lab-05.json`: release `lab-05-start-v1`, base_commit `101fa15` (v0.4.0), entry_parent `101fa15`.

| Стан | Commit | Зміст |
|---|---|---|
| v0.4.0 (вхід) | `101fa15` | завершена ЛР4 |
| vulnerable | `a45c08f` | scaffold lab-05-start-v1, unsafe `innerHTML` для опису й коментарів |
| seed коментаря | `9c54c24` | публічний коментар …0005 з marker (ще vulnerable rendering) |
| fixed XSS | `8afcf4c` | safe DOM helper у `browser-lab.js`, DOM-тести |
| CORS | `74c7ee3` | Development policy `Lab05BrowserProbe`, лише `http://localhost:4173`, `AllowCredentials()` |
| CSP + docs | commit із тегом `v0.5.0` | `Content-Security-Policy` (enforcement) у спільній middleware; тег `v0.5.0`, `main` |

Передавання: `git push` до origin: гілка `lab/5-browser-xss`, тег `v0.5.0`, `main`.

Механізм сеансу (Application → Storage → Cookies → http://localhost:5080), без Value: `.AspNetCore.Identity.Application`, Domain `localhost`, Path `/`, Session, HttpOnly — так, Secure — ні, SameSite=Lax.

## Гіпотеза й REG-XSS-01 (Для всіх)

Карта: `docs/source-to-sink.md`.

**Гіпотеза.** Значення з поля «Опис нового інциденту» (`#edit` → `description`) зберігається в PostgreSQL `incidents.description`, повертається через `GET /api/incidents/{id}` у JSON-полі `description` і передається у `#description.innerHTML` у `browser-lab.js` `load()` як HTML-розмітка (контекст HTML parser); тому, якщо текст містить тег з inline event handler, браузер інтерпретує дані не як звичайний текст, а створює елемент і виконує JavaScript у сеансі будь-кого, хто відкриє запис.

**REG-XSS-01 (повторювана процедура).**
- Передумови: commit `8afcf4c` або новіший; `docker compose --env-file infra/.env.example -f infra/compose.yaml up -d --wait`; `$env:SeedUsers__Password` задано поза Git; `dotnet run --project src/SecureLab.Api -- --reset-database`; `dotnet run --project src/SecureLab.Api --launch-profile http`; Chrome з DevTools (Disable cache).
- Вхід: точний рядок з `resources/lab05-marker.txt`.
- Кроки: `/auth-lab.html` → вхід alice (204) → `/browser-lab.html` → F5 → у Console `document.querySelector("#lab05-marker-target").getAttribute("data-lab05-marker")` = `null` → назва `LR5 marker`, опис = marker → «Створити й прочитати» → повторити перевірку; окремий сеанс morgan → «Прочитати» той самий Guid; seed-інцидент `20000000-0000-0000-0000-000000000001` (коментар …0005); у Console — `tests/browser/description-dom.js` і `tests/browser/positive-render.js`.
- Очікуваний результат (fixed): `POST 201`, `GET 200`; на сторінці видно рядок marker символ у символ; у `#description` і `#comments > p` — лише текстові вузли; запиту `x` у Network немає; перевірка повертає `null`; обидва тести виводять `PASS`.
- Негативний контроль (vulnerable `a45c08f`): у `#description` створено `<img src="x" onerror=…>`, перевірка повертає `'executed'`, DOM-тест падає `Description text changed (render 1)`.

| Спостереження | До fix (`a45c08f`) | Після fix (`8afcf4c`) | Доказ |
|---|---|---|---|
| Значення в API (`description`, запис `3c5d01b9-9f73-4fd4-8853-d38cec0f6a05`) | дорівнює marker | дорівнює marker (без змін) | рис. 6, 11 |
| DOM основного Description | `<div id="description">` містить елемент `<img src="x" onerror="…">` | один текстовий вузол, `childElementCount = 0` | рис. 6, 11 |
| Дія marker | `'executed'` (Alice і Morgan), запит `x` у Network | `null`, запиту `x` немає | рис. 6, 8, 11 |
| Коментар …0005 (`comments[].text`) | `<p>` містить `<img>`, `'executed'` | `<p>` з текстом marker, `null` | рис. 7, 11 |
| Апостроф/лапки, `5 < 7 і 9 > 3`, `Київ — Ω` | відображено без змін | відображено без змін | рис. 5, 12 |
| `<b>жирний</b> текст` | створено елемент `<b>`; positive-render: `Error: Rendered text differs` (textContent = `жирний текст`) | видно рядок `<b>жирний</b> текст`, елементів немає | рис. 5, 12 |
| Довжина 4000 символів (власне правило ЛР2: ≤ 4000) | — (тест зупинився раніше) | збережено й відображено без змін | рис. 12 |
| Вікно Morgan: GET і перевірка marker; контроль Bob | Morgan: GET 200, `'executed'`; Bob: GET 404, `null` | Morgan: GET 200, `null` | рис. 8, 11 |

**Finding.**
- Актив: сеанс браузера користувача, який відкриває інцидент (Analyst Morgan), і всі дані/дії, доступні від його імені.
- Передумови: локальний обліковий запис Reporter (Alice) із правом створити інцидент; контроль над полем опису.
- Першопричина: недовірене збережене значення `Incident.Description` (і `IncidentComment.Text`) передається в HTML sink `innerHTML` у `browser-lab.js` `load()`; браузер розбирає його як розмітку, а `onerror` — як код.
- Вплив на стенді: marker лише встановив атрибут `data-lab05-marker="executed"` на `#lab05-marker-target`; мережевих запитів до сторонніх host, читання cookie/storage не було.
- Клас: stored XSS (значення збережено в БД і виконується під час пізнішого перегляду іншим користувачем) з небезпечним DOM-перетворенням на клієнті (`innerHTML`).
- Виправлення: safe DOM rendering — helper `setText` (`textContent`) і `createTextElement` + `replaceChildren` для обох полів; formatted HTML у сценарії 2-A заборонено, sanitizer не потрібен.
- Retest: той самий marker, той самий запис — текст, а не код (рис. 11, 12).
- Залишковий ризик: інші клієнти, що можуть з'явитися пізніше (нові sinks); сторонній Scalar UI у Development; URL/attribute contexts, якщо колись з'являться посилання з даних; CSP — лише додатковий шар.

## CORS і REG-CORS-01 (Для всіх)

Прогноз (заповнено до зміни policy):

| Сценарій | Чи доходить request до API? | Чи може JavaScript прочитати response? | Чому |
|---|---|---|---|
| same-origin 5080 → API | так | так | той самий origin, CORS не потрібен |
| simple GET 4173 → API | так | ні без валідної CORS-відповіді; так після policy | SOP у браузері; рішення за `Access-Control-Allow-Origin` |
| simple GET 4174 → API | так | ні (origin поза allowlist) | SOP/CORS |
| curl/.http → API | так | не застосовується | не browser JavaScript, SOP не діє |
| preflighted 4173 → API («Добре / Відмінно») | спочатку OPTIONS; actual GET лише після успішного preflight | так, після preflight з дозволеним origin/method/header | browser preflight і CORS |

Команди probes (Windows, з кореня проєкту, кожна у своєму терміналі):
```
py -3 -m http.server 4173 --bind localhost --directory demonstrations/cors-probe
py -3 -m http.server 4174 --bind localhost --directory demonstrations/cors-probe
```
Policy `Lab05BrowserProbe` — **лише Development** (`builder.Environment.IsDevelopment()` / `app.Environment.IsDevelopment()`), `WithOrigins("http://localhost:4173")`, `WithMethods("GET")`, `WithHeaders("X-Lab-Cors-Probe")`, `AllowCredentials()`; `UseRouting()` → `UseCors` → `UseAuthentication` → `UseAuthorization`. Це навчальний стенд; штатна топологія — same-origin `http://localhost:5080`. 4174 — негативний контроль. У Production policy не реєструється.

| Клієнт / простий запит | До policy | Fixed state | Status, ACAO, Console / доказ |
|---|---|---|---|
| Same-origin 5080 | 200, читається | 200, читається | штатний клієнт, CORS не задіяний |
| Allowed 4173 | `TypeError: Failed to fetch`; GET дійшов, ACAO відсутній | `{status: 200, body: '{"status":"ready"}'}` | ACAO: `http://localhost:4173` (рис. 13, 14) |
| Disallowed 4174 | `TypeError: Failed to fetch` | `TypeError: Failed to fetch`; GET дійшов до API, ACAO відсутній | рис. 13, 14 |
| Direct HTTP / curl | 200 | 200; ACAO лише для Origin 4173 | рис. 18 |

Перевірка порядку (з 4173 без cookie): `await fetch("http://localhost:5080/api/incidents").then(r => r.status)` → `401` прочитано кодом сторінки, слів `blocked by CORS policy` немає (рис. 16).

REG-CORS-01: (1) browser — дії вище на 4173/4174 з Network, де request іде на `http://localhost:5080/health` з `Origin`; (2) HTTP — `curl.exe -sS -D - -o NUL -H "Origin: http://localhost:4173" "http://localhost:5080/health"` → 200 + `Access-Control-Allow-Origin: http://localhost:4173` + `Access-Control-Allow-Credentials: true`; те саме з `Origin: http://localhost:4174` → 200 без жодного `Access-Control-*` (рис. 18). Різниця browser/direct: SOP/CORS застосовує браузер до web content; curl не є таким клієнтом і читає відповідь, але проходить ті самі серверні authentication/authorization (401 для `/api/incidents` без cookie).

## Додатково для Добре та Відмінно

Другий flow — `docs/source-to-sink.md`, потік 2. Публічний seed-коментар `30000000-0000-0000-0000-000000000005` (Morgan, `IsInternal = false`) до `20000000-…-0001`; тести ЛР4 точної кількості коментарів не перевіряють, тому похідні очікування не змінювались. Єдиний safe helper: `setText(element, value)` і `createTextElement(tagName, value)` у `src/SecureLab.Api/Client/browser-lab.js`; виклики — `#title`, `#description`, кожен `#comments > p`.

Preflight (запит із `X-Lab-Cors-Probe: stage-3`): 4173 — `OPTIONS /health 204` з `Access-Control-Allow-Origin: http://localhost:4173`, `-Methods: GET`, `-Headers: X-Lab-Cors-Probe` (+ `-Credentials: true`), потім `GET 200`; 4174 — `OPTIONS 204` без `Access-Control-*`, actual GET не надіслано (рис. 15). До policy: `OPTIONS 405` з обох origins.

Cookie-дослід (кнопка «GET» probe, `credentials: "include"`, `/api/incidents`): 4173 після входу Alice — `200: […]`, request має Cookie та `Origin: http://localhost:4173`, response — ACAO `http://localhost:4173` + `Access-Control-Allow-Credentials: true`; 4174 — запит із cookie дійшов до API і виконаний, але JavaScript відповідь не отримав; запит без cookie з 4173 до `/api/incidents` — 401, прочитано кодом сторінки (рис. 16, 17). Кінцевий `AllowCredentials()` — лише в Development policy для одного origin 4173. Review XSS/CORS/CSRF/authorization — у звіті DEL-03.

| Директива CSP | Фактичні ресурси застосунку | Обране джерело / причина |
|---|---|---|
| default-src | усі ресурси з 5080 | `'self'` — fallback для неявних типів |
| script-src | `/app.js`, `browser-lab.js`, `auth-lab.js` (зовнішні файли, inline немає) | `'self'`, без `unsafe-inline` |
| style-src | `styles.css` | `'self'` |
| connect-src | `fetch` до `/api/...`, `/health` того самого origin | `'self'`; probes 4173/4174 не додано — це тимчасовий стенд |
| img-src | власних зображень немає | `'self'` |
| frame-ancestors | вбудовування не потрібне | `'none'` (не має fallback до default-src, тому явно) |
| object-src / base-uri / form-action | плагіни не потрібні; `<base>` немає; форми лише на свій origin | `'none'` / `'self'` / `'self'` |

Місце зміни: наявна спільна middleware `app.Use(...)` у `Program.cs` після `UseStatusCodePages` (там уже були `nosniff` і `Referrer-Policy`); виняток — лише `/scalar` у Development (сторонній UI-package Scalar; залишковий ризик). Enforcement: документ 200, один header `Content-Security-Policy`; сторінки `/`, `/browser-lab.html`, `/auth-lab.html` працюють без порушень; `new Image().src = "http://localhost:4173/x.png"` → `…violates…"img-src 'self'"… The action has been blocked.` (рис. 19).

| Header / control | Фактичне значення | Ризик і межа захисту / policy rationale |
|---|---|---|
| X-Content-Type-Options | `nosniff` | забороняє MIME sniffing (наприклад, виконання як script відповіді з іншим Content-Type); не замінює правильний `Content-Type` і validation |
| Referrer-Policy | `no-referrer` | не передає URL сторінки (Guid інцидентів у адресі) іншим сайтам; клієнт не має переходів, яким потрібен Referer, тому суворе значення відповідає потребам; не дозволяє зберігати secrets в URL |
| frame-ancestors | `'none'` | забороняє вбудовування в `<iframe>` будь-якого origin — захист від clickjacking; не замінює authorization чи XSS fix |

## Додаткова перевірка (понад рівень «Добре»)

DOM-тест `tests/browser/description-dom.js` (запуск цілком у Console `/browser-lab.html`, Google Chrome): vulnerable `a45c08f` — `Error: Description text changed (render 1)`: `textContent` блоку з `<img>` порожній (рис. 9); fixed `8afcf4c` — `PASS: description and 0 comment(s)…` для marker-запису і `PASS: description and 2 comment(s)…` для seed `…0001`, повторний render без дублювання (рис. 12). Позитивні рядки — `tests/browser/positive-render.js`: на vulnerable FAIL `Rendered text differs` на `<b>жирний</b> текст`, на fixed PASS для всіх п'яти рядків, включно з 4000 символів (рис. 5, 12).
