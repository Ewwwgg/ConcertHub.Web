# Розгортання ConcertHub.Web в Azure

Це інструкція для середовища з активною Azure-підпискою. До підтвердження підписки й витрат не створюйте ресурси. Локальні скриншоти та консольні журнали не підтверджують роботу Key Vault, Managed Identity чи Application Insights у хмарі. Оплата завжди навчальна: застосунок не приймає реквізити картки й не викликає платіжні системи.

## 1. Підписка і бюджет

1. В [Azure Portal](https://portal.azure.com/) відкрийте **Subscriptions**, виберіть активну підписку та перевірте, чи є можливість створити App Service, Key Vault, Application Insights і Log Analytics workspace. Не змінюйте план на платний автоматично.
2. Виберіть регіон, де доступний безкоштовний **App Service Free F1** і потрібний стек .NET. F1 обмежений квотами й не призначений для продуктивного навантаження. Якщо потрібний стек або F1 не доступні, зупиніться і погодьте альтернативу.
3. F1 не робить усю систему безкоштовною: окремо перевірте [ціни Key Vault](https://azure.microsoft.com/pricing/details/key-vault/) і [Azure Monitor](https://azure.microsoft.com/pricing/details/monitor/). Для короткого демонстраційного запуску налаштуйте бюджет/сповіщення та коротке утримання і, за потреби, обмеження приймання телеметрії. Сповіщення про бюджет не є автоматичним вимикачем витрат.

## 2. Створіть окремі ресурси

В одній окремій навчальній Resource Group створіть:

- **Web App**: Publish = **Code**, Linux, .NET 10 LTS, F1 за наявності. Увімкніть **HTTPS Only**. Не вмикайте додаткову автоматичну інструментацію Application Insights для App Service: телеметрію підключає код застосунку.
- **Key Vault**: Standard, модель дозволів **Azure role-based access control**. Не використовуйте спільний Vault, не вимикайте захист мережі чинного сховища. Для окремого демонстраційного Vault перевірте доступ із Web App до його HTTPS endpoint; VNet/private endpoint можуть потребувати сумісного плану й окремого погодження.
- **Application Insights** з окремим Log Analytics workspace. Connection string скопіюйте зі сторінки **Overview** безпосередньо у форму нового секрету, не вставляючи в термінал, чат чи файли репозиторію. У цьому навчальному варіанті Managed Identity читає connection string; вона не є автентифікацією відправника телеметрії. Не вимикайте інструментальний ключ для ingest, якщо не налаштовували окремо Entra-автентифікацію Azure Monitor.

У розділі **Key Vault → Objects → Secrets** створіть два записи:

| Ім'я в Key Vault | Ключ IConfiguration | Як отримати значення |
| --- | --- | --- |
| `ApplicationInsights--ConnectionString` | `ApplicationInsights:ConnectionString` | Connection string щойно створеного Application Insights. |
| `PaymentSettings--ApiSecretToken` | `PaymentSettings:ApiSecretToken` | Новий навчальний секрет; не використовуйте значення з README, дефолт або ключ реальної платіжної системи. |

Оператор, який додає значення, повинен мати право запису секретів за своїм процесом доступу; це **не** роль для вебзастосунку. Не додавайте значення секретів у **App Service → Environment variables**. Вони мають надходити з Vault.

## 3. Managed Identity з мінімальними правами

1. **Web App → Settings → Identity → System assigned**: установіть **On**, збережіть і зафіксуйте Object/Principal ID. Використовується ідентичність саме цього застосунку, а не обліковий запис розробника.
2. **Key Vault → Access control (IAM) → Add role assignment**: призначте в межах **цього Vault**, а не Resource Group або підписки, роль [Key Vault Secrets User](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles/security#key-vault-secrets-user) системній ідентичності Web App. Вона має два потрібні DataActions: читання метаданих і читання значень секретів. Не надавайте Contributor, Owner, Secrets Officer чи адміністраторський доступ і не дублюйте дозволи іншою роллю.
3. Провайдер `AddAzureKeyVault` спочатку перелічує метадані (**List**), а потім читає значення (**Get**) відібраних секретів. Роль лише на рівні окремих секретів не забезпечує першу операцію на всьому Vault. Саме тому Vault окремий для цього застосунку, а код додатково імпортує лише дві дозволені назви. Цей фільтр не замінює Azure RBAC.
4. **Web App → Environment variables**: установіть `KeyVault__Enabled=true` і `KeyVault__VaultUri=https://<vault-name>.vault.azure.net/`. Також установіть `AllowedHosts=<app-name>.azurewebsites.net` (точне ім’я зі сторінки Overview). Використовуйте `Production`, не `Development`. В Azure конфігурація не використовує локальні User Secrets, а код перекриває нижчі джерела для двох ключів перед додаванням Vault. Не додавайте інші джерела конфігурації поверх Vault із цими ключами.
5. Після надання ролі зачекайте на її поширення й перезапустіть застосунок. Якщо старт завершується безпечною загальною помилкою з'єднання, перевірте system-assigned identity, правильний URI, область RBAC і HTTPS-доступ Web App до Vault. Не вмикайте логування вмісту SDK-запитів і не друкуйте конфігурацію.

## 4. Публікація і коротка перевірка

Команди нижче не містять секретів. Виконайте їх з кореня репозиторію після створення й налаштування описаних ресурсів:

```powershell
az login
az account list --query "[?state=='Enabled'].{name:name,id:id}" -o table
# Зупиніться, якщо список порожній або немає погодженого бюджету.
az account set --subscription '<subscription-id>'
dotnet publish ./src/ConcertHub.Web/ConcertHub.Web.csproj -c Release -o ./publish
Compress-Archive -Path ./publish/* -DestinationPath ./concerthub.zip -Force
az webapp deploy --resource-group '<resource-group>' --name '<app-name>' --src-path ./concerthub.zip --type zip
```

Відкрийте HTTPS-адресу із **Web App → Overview**, виберіть квиток і виконайте симуляцію. Зафіксуйте результат і список двох **імен** секретів без їхніх значень. Додатковим підтвердженням служить призначення ролі ідентичності Web App. Не показуйте значення секретів, вкладку конкретної версії секрету, файл середовища або connection string. Після планової ротації перезапустіть застосунок: провайдер читає секрети на старті.

## 5. Знайдіть події в Application Insights

Відкрийте **Application Insights → Logs**, задайте нещодавній інтервал, зачекайте кілька хвилин після симуляції. У контексті компонента використовуйте:

```kusto
customEvents
| where timestamp > ago(1h)
| where name in ("ConcertHub.PaymentApproved", "ConcertHub.PaymentRejected")
| project timestamp, name, outcome=tostring(customDimensions.Outcome),
          reason=tostring(customDimensions.Reason),
          concertId=tostring(customDimensions.ConcertId)
| order by timestamp desc
```

У контексті Log Analytics workspace еквівалентний запит:

```kusto
AppEvents
| where TimeGenerated > ago(1h)
| where Name in ("ConcertHub.PaymentApproved", "ConcertHub.PaymentRejected")
| project TimeGenerated, Name, outcome=tostring(Properties.Outcome),
          reason=tostring(Properties.Reason), concertId=tostring(Properties.ConcertId)
| order by TimeGenerated desc
```

Шукайте лише фіксовані поля `Outcome`, `Reason`, `ConcertId`: події не містять токенів, реквізитів карток, даних користувачів чи номера бронювання. Локальна консоль розрізняє Information/Error. У хмарі це custom events через Azure Monitor OpenTelemetry; у таблиці подій рівень журналу не зберігається, тому використовуйте поле `Outcome`. Автоматичні трасування HTTP-запитів не вмикаються. За замовчуванням експорт телеметрії локально не налаштований. Компонент, створений для завдання, не потрібно залишати розгорнутим після демонстрації; після збереження доказів приберіть тільки власні навчальні ресурси за погодженням власника.

Офіційні джерела: [App Service .NET](https://learn.microsoft.com/azure/app-service/app-service-web-get-started-dotnet), [Managed Identity в App Service](https://learn.microsoft.com/azure/app-service/overview-managed-identity), [провайдер Azure Key Vault для ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/key-vault-configuration?view=aspnetcore-10.0), [custom events в Azure Monitor Exporter](https://learn.microsoft.com/dotnet/api/overview/azure/monitor.opentelemetry.exporter-readme#customevents), [таблиці Application Insights](https://learn.microsoft.com/azure/azure-monitor/app/data-model-complete).
