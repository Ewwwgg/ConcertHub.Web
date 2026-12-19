# ConcertHub.Web

Навчальне домашнє завдання IT STEP «Безпека рівня Enterprise. Захист платіжних секретів додатка». ConcertHub — україномовний адаптивний каталог вигаданих концертів на ASP.NET Core MVC (.NET 10). Можна обрати концерт, кількість квитків і симулювати оплату. Немає платіжного провайдера, введення даних картки, бронювання чи списання грошей.

## Локальний запуск

Потрібен [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Команди виконуйте з кореня репозиторію:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet user-secrets --project src/ConcertHub.Web set 'PaymentSettings:ApiSecretToken' ([guid]::NewGuid().ToString('N')) | Out-Null
dotnet run --project src/ConcertHub.Web --no-launch-profile --urls http://localhost:5083
```

На Bash / Zsh:

```bash
export ASPNETCORE_ENVIRONMENT=Development
dotnet user-secrets --project src/ConcertHub.Web set 'PaymentSettings:ApiSecretToken' "$(python3 -c 'import uuid; print(uuid.uuid4().hex)')" >/dev/null
dotnet run --project src/ConcertHub.Web --no-launch-profile --urls http://localhost:5083
```

Відкрийте [http://localhost:5083](http://localhost:5083), оберіть концерт і натисніть кнопку симуляції. Сервер поверне HTTP 200 і запише подію **Information / 4100**. Щоб перевірити відхилення, зупиніть застосунок, виконайте команду нижче і запустіть його знову. Оплата буде відхилена з HTTP 503, у журналі з’явиться **Error / 4101**.

```sh
dotnet user-secrets --project src/ConcertHub.Web remove 'PaymentSettings:ApiSecretToken'
```

У `appsettings.json` значення порожнє. Симулятор читає його через `IConfiguration` і відхиляє оплату, якщо значення відсутнє, порожнє, складається з пробілів або є шаблонним (`default`, `demo-default`, `changeme`, `change-me`, `replace-me`, `your-secret-token`; регістр не має значення). Будь-яке інше непорожнє значення лише вмикає навчальну симуляцію, а не авторизує платіж. User Secrets зберігаються поза Git і не шифруються; використовуйте їх лише локально та не публікуйте вміст. Ціну й підсумок обчислює сервер; форма захищена від підроблення запитів і приймає від 1 до 5 квитків.

## Azure та Application Insights

[Інструкція з розгортання й запити KQL](docs/azure.md): Azure App Service із системною Managed Identity, окремий Key Vault і роль `Key Vault Secrets User` на цьому сховищі. Конфігураційний провайдер використовує `Azure.Extensions.AspNetCore.Configuration.Secrets` та `Azure.Identity`, читаючи лише `ApplicationInsights--ConnectionString` і `PaymentSettings--ApiSecretToken`. Після ввімкнення Key Vault застосунок не підставить резервний локальний токен замість відсутнього секрету.

За наявності рядка підключення телеметрія надсилає `ConcertHub.PaymentApproved` і `ConcertHub.PaymentRejected`. У подіях є лише результат, категорія причини та ідентифікатор концерту. Значення токена не записується ані до журналів, ані до телеметрії.

**Статус Azure:** у перевіреному каталозі Azure не відображалося жодної підписки. Хмарні ресурси не створювалися; App Service, Managed Identity, читання реального Key Vault і доставка подій до Application Insights не перевірені наживо. Скріншот журналу нижче стосується локального ASP.NET Core, а не Application Insights.

## Відтворення перевірки

```sh
dotnet build src/ConcertHub.Web -c Release
python -m pip install playwright Pillow
python -m playwright install chromium
python tests/verify.py
```

Сценарій публікує Release-збірку й перевіряє її в Chromium. Для кожного сценарію він використовує окреме локальне сховище User Secrets та вилучає його після перевірки. У браузері перевіряються каталог, мобільний вигляд, вибір квитків, підсумок, успіх і відхилення оплати, обмеження кількості, antiforgery і невідомий концерт. Скрипт також перевіряє рівні журналювання, відсутність тестового токена в HTML, повному локальному журналі та відстежуваних Git файлах.

## Скріншоти

| Доказ | Файл |
| --- | --- |
| Каталог концертів | [01-catalog](Screenshots/01-catalog.webp) |
| Успішна симуляція оплати | [02-payment-approved](Screenshots/02-payment-approved.webp) |
| Відхилена симуляція без User Secret | [03-payment-rejected](Screenshots/03-payment-rejected.webp) |
| Фактичні події з чотирьох локальних запусків | [04-local-logs](Screenshots/04-local-logs.webp) |
| Каталог на мобільному екрані | [05-catalog-mobile](Screenshots/05-catalog-mobile.webp) |
| Вибір квитка | [06-checkout](Screenshots/06-checkout.webp) |
