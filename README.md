# منظومة «تراسل» للإدارة الإلكترونية والأرشفة (Tarasol v2.0)

**«تراسل»** نظام عام وقابل للتخصيص لإدارة المراسلات الإدارية والأرشفة الإلكترونية والعمل المؤسسي في أي جهة أو مؤسسة أو شركة. مبني وفق **معمارية ثلاثية مستقلة (3-Tier Decoupled Architecture)** دون أي ربط برمجي مباشر بين الواجهات والخادم الخلفي، وبالاعتماد على عقد `OpenAPI` موحّد.

> **ملاحظة:** النظام عام بالكامل (White-Label / Multi-Organization Ready)؛ تُحدَّد هوية الجهة، الشعار، الترويسة، التذييل، الألوان، وأيام العمل والإجازات ديناميكياً من خلال **معالج التأسيس الأول** أو **استوديو الهوية والترويسة** في لوحة التحكم الإدارية.

---

## 1. أبرز المزايا

- **إدارة دورة حياة المراسلات كاملة:** قيد الوارد والصادر والداخلي، التسلسل الرقمي الذري السنوي (`SQL SEQUENCE`)، وتطبيع البحث العربي.
- **نظام إحالات وتتبع متقدم:** عهدة مفردة (`Single-Holder`)، ثلاث أنماط للإحالة (حصرية / مشتركة للرد / للاطلاع)، إرجاع وتكليف داخلي، وسجل مسار زمني غير قابل للتعديل.
- **الأرشفة الإلكترونية والماسح الضوئي:** أرشفة الصناديق والملفات الموضوعية، ربط المرفقات المشفّرة (`FileVault`)، وطباعة الملصقات الحرارية والباركود (`Code 128` + `QR` موقّع بـ `HMAC`).
- **استوديو الهوية والخطابات والتقارير (28 تقريراً):** تخصيص الشعار والترويسة والتذييل والألوان والخطوط وتصدير PDF (`QuestPDF`) وWord (`DOCX`) وExcel (`XLSX`) مع معاينة فورية.
- **التوقيع الإلكتروني وحماية البيانات (`PKI` / `DLP`):** توقيع إلكتروني محمي برمز PIN، علامة مائية تتبّعية ضد التسريب، وسجل تدقيق جنائي (`Append-Only`).
- **الحوكمة والأمان:** عزل الصلاحيات (`RBAC` + `RLS`)، اعتماد ثنائي للعمليات الحساسة (`Maker-Checker`)، حماية من القفل والهجمات (`Argon2id` + `JWT` + `HttpOnly Refresh Cookie`)، وحساب تلقائي لمؤشرات مستوى الخدمة (`SLA`) وفق التقويم الهجري والميلادي.
- **معالج التأسيس الأول (`Zero-Seed`):** تثبيت إنتاجي نظيف دون حسابات مفروضة؛ ينشئ المسؤول الأول اسم الجهة والشعار وحساب الإدارة عند التشغيل الأول.
- **التحديث والنشر:** حزم نشر لإدارة `IIS + SQL Server`، نسخ احتياطي موحّد (`3-2-1`)، مثبّت سطح مكتب `Inno Setup`، حزم `MSIX`، ودعم التحديث التلقائي (`Velopack`).

---

## 2. هيكل المستودع والمعمارية

```text
Tarasol/
├── backend/                     # الطرف الأول: الخادم الخلفي وقاعدة البيانات (.NET 8 Clean Architecture)
│   ├── Tarasol.Backend.sln
│   ├── src/
│   │   ├── Tarasol.Domain/          # الكيانات وقواعد العمل (BR-01..BR-11) والحساب الهجري وأيام العمل
│   │   ├── Tarasol.Application/     # حالات الاستخدام (CQRS / Interfaces) والتقارير RPT-01..RPT-28
│   │   ├── Tarasol.Infrastructure/  # EF Core + Dapper + QuestPDF + ClosedXML + FileVault + Backups
│   │   └── Tarasol.Api/             # نقاط REST + SignalR (/hubs/notifications) + Health Checks
│   ├── tests/                       # اختبارات Domain / Application / Integration
│   └── deploy/                      # سكربتات SQL + IIS + النسخ الاحتياطي 3-2-1 + اختبارات الحمل k6
│
├── frontend/                    # الطرف الثاني: تطبيق الموظفين المكتبي (WPF .NET 8 / MVVM)
│   ├── Tarasol.Desktop.sln
│   ├── src/Tarasol.Desktop.Wpf/     # واجهة الموظفين RTL + الماسح الضوئي + الباركود/ZPL
│   ├── tests/Tarasol.Desktop.Tests/
│   └── packaging/                   # بناء حزمة MSIX (.appinstaller) ومثبّت Inno Setup وتوزيع GPO
│
├── admin-panel/                 # الطرف الثالث: بوابة إدارة تقنية المعلومات (React / Vite / TanStack)
│   ├── src/                         # الشاشات الإدارية (الحوكمة، الهوية، المستخدمون، الصلاحيات، التقويم، التدقيق، التشغيل)
│   ├── vite.config.ts               # وكيل التطوير /api و/hubs و/health إلى http://localhost:5000
│   └── package.json
│
└── contracts/
    └── openapi.json                 # عقد الواجهات الموحّد لتوليد أنواع عميل C# و TypeScript
```

أدلة إضافية داخل المستودع:
- [DEPLOYMENT_GUIDE_AR.md](./DEPLOYMENT_GUIDE_AR.md) — دليل النشر في بيئة الإنتاج (`Windows Server + IIS + SQL Server`).
- [USER_GUIDE_AND_SCENARIOS.md](./USER_GUIDE_AND_SCENARIOS.md) — دليل المستخدم وسيناريوهات الاختبار والتشغيل.

---

## 3. المتطلبات الأساسية (Prerequisites)

تأكد من توفر الأدوات التالية قبل التشغيل المحلي:

1. **.NET 8 SDK** (`8.0` أو أحدث).
   - إذا كان الأمر `dotnet --version` يظهر إصداراً أقدم في `PATH`، وكان `.NET 8` مثبّتاً في مجلد المستخدم المحلي، فاستخدم المتغير التالي في PowerShell:
     ```powershell
     $dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
     if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }
     & $dotnet --version
     ```
2. **SQL Server 2019+** أو **SQL Server Express LocalDB (`(localdb)\MSSQLLocalDB`)** لبيئة التطوير المحلية:
   ```powershell
   sqllocaldb info MSSQLLocalDB
   sqllocaldb start MSSQLLocalDB
   ```
3. **Node.js (v18+ أو v20+) و `npm`** لتشغيل وبناء لوحة التحكم (`admin-panel/`).
4. **نظام التشغيل:** Windows 10/11 (x64) لتشغيل تطبيق الموظفين WPF `.NET 8`.

---

## 4. التشغيل السريع محلياً (4 خطوات)

> نفّذ الأوامر التالية من مجلد **`Tarasol/`** باستخدام **Windows PowerShell**.

### الخطوة 1: تهيئة قاعدة البيانات (اختيارياً مع بيانات تجريبية)

#### أ) وضع التأسيس النظيف (`--seed` — موصى به للإنتاج)
ينشئ قاعدة البيانات `TarasolDb` ويطبّق جميع ترحيلات **EF Core** وسكربت الصلاحيات والمشاهدات `01_audit_permissions_and_views.sql` **دون مستخدمين مفروضين** لتظهر شاشة معالج التأسيس الأول:

```powershell
cd Tarasol
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet run --project backend\src\Tarasol.Api\Tarasol.Api.csproj -- --seed
```

#### ب) وضع البيانات التجريبية للتطوير (`--seed-demo` — التطوير فقط)
يزرع هيكلاً تنظيمياً عاماً وقوالب خطابات وأدواراً وحسابات تجريبية للاختبار السريع:

```powershell
& $dotnet run --project backend\src\Tarasol.Api\Tarasol.Api.csproj -- --seed-demo
```

> **ملاحظة:** في بيئة التطوير يُستخدم الاتصال الافتراضي في `backend/src/Tarasol.Api/appsettings.json`:
> `Server=(localdb)\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;`
> ويمكن تخصيص كلمة المرور التجريبية عبر متغير البيئة `$env:Seed__BootstrapPassword`.

---

### الخطوة 2: تشغيل الخادم الخلفي (`Tarasol.Api`)

في نافذة PowerShell الأولى:

```powershell
cd Tarasol
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet run --project backend\src\Tarasol.Api\Tarasol.Api.csproj
```

يعمل الخادم في بيئة `Development` على:
- **الرابط الرئيسي للخادم:** `http://localhost:5000`
- **واجهة التوثيق Swagger UI:** `http://localhost:5000/swagger`
- **نقاط فحص الصحة:** `http://localhost:5000/health` و `http://localhost:5000/health/ready`
- **مركز الإشعارات الفورية SignalR:** `http://localhost:5000/hubs/notifications`

---

### الخطوة 3: تشغيل لوحة التحكم الإدارية (`admin-panel/`)

اترك الخادم الخلفي يعمل، وافتح **نافذة PowerShell ثانية**:

```powershell
cd Tarasol\admin-panel
npm install   # في المرة الأولى أو عند عدم وجود node_modules
npm run dev
```

- تفتح اللوحة في المتصفح عبر: **`http://localhost:8080`**
- يتم توجيه طلبات `/api` و`/hubs` و`/health` تلقائياً إلى `http://localhost:5000` عبر وكيل Vite في `admin-panel/vite.config.ts` (حيث `VITE_API_BASE_URL` فارغ في `.env.development`).
- هذه البوابة مخصصة **فقط** لحسابات إدارة تقنية المعلومات (`RoleCodes.ItSystemAdmin` مع `IsAdminAppAllowed = true`).

---

### الخطوة 4: تشغيل تطبيق الموظفين المكتبي (`Tarasol.Desktop.Wpf`)

اترك الخادم الخلفي يعمل، وافتح **نافذة PowerShell ثالثة**:

```powershell
cd Tarasol
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet run --project frontend\src\Tarasol.Desktop.Wpf\Tarasol.Desktop.Wpf.csproj
```

- يتصل التطبيق افتراضياً بعنوان `http://localhost:5000` (انظر `AppConfiguration.cs`).
- لتوجيه التطبيق إلى خادم شبكة داخلي آخر:
  ```powershell
  $env:TARASOL_API_BASE_URL = "http://192.168.10.50:5000"
  & $dotnet run --project frontend\src\Tarasol.Desktop.Wpf\Tarasol.Desktop.Wpf.csproj
  ```
  أو بوضع ملف `appsettings.json` بجانب الملف التنفيذي يحتوي على `{ "ApiBaseUrl": "https://tarasol.local" }`.

---

## 5. الحسابات التجريبية (عند التشغيل بوضع `--seed-demo` فقط)

كلمة المرور الابتدائية لجميع الحسابات التجريبية: **`Tarasol@Demo2026!`** (ما لم تُغيَّر عبر `Seed:BootstrapPassword`).

| اسم المستخدم | الاسم التجريبي | المسمى الوظيفي | الدور / الصلاحية | نطاق الدخول والتطبيق |
|---|---|---|---|---|
| **`admin.sys1`** | أحمد محمد العلي | مدير نظام أول — أمن المعلومات | `ItSystemAdmin` (`AuthorityWide` / `TopSecret`) | **بوابة الويب الإدارية** + سطح المكتب |
| **`admin.sys2`** | خالد سعيد المنصور | مسؤول نظام احتياطي — التشغيل | `ItSystemAdmin` (`AuthorityWide` / `TopSecret`) | **بوابة الويب الإدارية** + سطح المكتب |
| **`chairman`** | سالم عبدالله الحسن | رئيس الجهة | `ExecutiveLeadership` (`AuthorityWide` / `TopSecret`) | تطبيق الموظفين WPF |
| **`mgr.admin`** | عبدالرحمن ناصر الكريم | مدير عام الشؤون الإدارية | `DepartmentManager` (`DepartmentAndChildren` / `Secret`) | تطبيق الموظفين WPF |
| **`clerk.inbox`** | مازن علي السالم | أخصائي قيد الصادر والوارد | `RegistryClerk` (`Department` / `Restricted`) | تطبيق الموظفين WPF |
| **`archivist.main`** | فاطمة حسن النوري | أمينة الأرشيف المركزي | `Archivist` (`AuthorityWide` / `Secret`) | تطبيق الموظفين WPF |
| **`mgr.legal`** | سمير إبراهيم الخالد | مدير عام الشؤون القانونية | `DepartmentManager` (`DepartmentAndChildren` / `Secret`) | تطبيق الموظفين WPF |
| **`audit.officer`** | نادية عمر الفهد | مراجع التخطيط والرقابة الداخلية | `AuditReviewer` (`AuthorityWide` / `Secret`) | تطبيق الموظفين WPF |

> **سياسات الأمان الفعّالة عند الدخول:**
> - يُقفل الحساب لمدة 15 دقيقة بعد 5 محاولات دخول فاشلة متتالية.
> - يُمنع الاعتماد الذاتي في طلبات التغيير الحساسة (`Maker-Checker`)، وتُحمى الجهة من تعطيل أو إزالة آخر حساب مسؤول نظام نشط.

---

## 6. تشغيل الاختبارات وتوليد العقود (`CI / Verification`)

### أ. اختبارات الخادم الخلفي (`backend/`)
تشمل اختبارات النطاق (`Domain`)، والتطبيق (`Application`)، والتكامل مع SQL Server LocalDB (`Integration`):

```powershell
cd Tarasol
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet test backend\Tarasol.Backend.sln
```

### ب. اختبارات تطبيق الموظفين WPF (`frontend/`)
```powershell
& $dotnet test frontend\Tarasol.Desktop.sln
```

### ج. فحص واختبار وبناء لوحة التحكم (`admin-panel/`)
```powershell
cd Tarasol\admin-panel
npm run lint
npm run test
npm run build
```

### د. تحديث عقد `OpenAPI` وتوليد أنواع TypeScript
عند تعديل أي نقطة نهاية في `Tarasol.Api`:
```powershell
cd Tarasol
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet run --project backend\src\Tarasol.Api\Tarasol.Api.csproj --no-launch-profile --environment Development -- --export-openapi contracts\openapi.json

cd admin-panel
npm run gen:api
```

---

## 7. التشغيل الإنتاجي والنسخ الاحتياطي والتحزيم (`Production & Ops`)

### 1. متغيرات الإنتاج الإلزامية للخادم (`Tarasol.Api`)
في ملف `backend/src/Tarasol.Api/appsettings.json` يُترك `"Jwt:SigningKey": ""` فارغاً عمداً لأغراض الأمان. في بيئة الإنتاج (`ASPNETCORE_ENVIRONMENT=Production`) يجب تمرير المتغيرات التالية عبر إعدادات الخادم أو متغيرات البيئة:
- `Jwt__SigningKey` — مفتاح توقيع قوي بطول لا يقل عن **32 بايت** (256 بت).
- `Vault__MasterKeyBase64` — مفتاح تشفير خزنة المرفقات (`AES-256`).
- `Security__QrHmacSecret` — مفتاح توقيع رموز `QR`.
- `ConnectionStrings__DefaultConnection` — سلسلة اتصال خادم SQL Server الإنتاجي.
- `Vault__RootPath` — مسار تخزين المرفقات المشفّرة (مثال: `C:\TarasolData\Vault`).
- `Backups__RootPath` — مسار حفظ حزم النسخ الاحتياطي الموحدة (مثال: `C:\TarasolBackups`).
- `Cors__AllowedOrigins__0` — عنوان بوابة الإدارة الإنتاجية عند التشغيل من أصل مختلف.

### 2. إعداد SQL Server الإنتاجي يدوياً (بديل عن `--seed`)
نفّذ السكربتات بالترتيب عبر `SSMS` أو `sqlcmd` قبل أول تشغيل:
1. `backend/deploy/sql/00_init_database.sql` (إنشاء `TarasolDb` بالترميز والخصائص المطلوبة والمخططات).
2. ترحيل الجداول (`--seed` أو `dotnet ef database update`).
3. `backend/deploy/sql/01_audit_permissions_and_views.sql`.

### 3. نشر IIS وجدار الحماية للخادم واللوحة
بصلاحيات المسؤول (Administrator):
```powershell
# بناء لوحة التحكم للإنتاج أولاً
cd Tarasol\admin-panel
npm run build

# نشر API ثم تهيئة IIS وجدار الحماية
.\backend\deploy\iis\Deploy-TarasolServer.ps1 -ApiPublishPath "C:\inetpub\TarasolApi" -AdminPortalPath "C:\inetpub\TarasolAdmin"
```
استخدم [نموذج appsettings.Production](./backend/deploy/iis/appsettings.Production.example.json) مرجعاً فقط، وأدرج المفاتيح وسلسلة الاتصال الفعلية عبر مخزن أسرار أو متغيرات بيئة IIS.

### 4. النسخ الاحتياطي الموحد (`3-2-1`) والتحقق من الاستعادة (`DR`)
```powershell
.\backend\deploy\backup\run-unified-backup.ps1 -JobType FULL -SqlServerInstance "(localdb)\MSSQLLocalDB" -DatabaseName "TarasolDb" -VaultPath "C:\TarasolData\Vault" -LocalBackupRoot "C:\TarasolBackups"
.\backend\deploy\backup\restore-dr-verify.ps1
```

### 5. تحزيم تطبيق الموظفين (`MSIX` / `Inno Setup` / `GPO`)
```powershell
# بناء حزمة MSIX x64 من مجلد frontend/packaging/
.\frontend\packaging\Build-MsixPackage.ps1 -Version "2.0.0.0"

# التثبيت التلقائي في أجهزة الموظفين عبر Group Policy Startup Script
.\frontend\packaging\gpo\Install-TarasolDesktop.ps1

# تعيين عنوان API على مستوى الجهاز دون إعادة بناء MSIX
.\frontend\packaging\gpo\Install-TarasolDesktop.ps1 -ApiBaseUrl "https://tarasol.local"
```

### 6. اختبار التحمّل والأداء (`k6`)
أثناء عمل الخادم `Tarasol.Api`:
```powershell
k6 run backend\deploy\k6\tarasol-load-test.js
```

---

## 8. استكشاف الأخطاء الشائعة

| الأعراض | السبب المحتمل | الحل |
|---|---|---|
| `The current .NET SDK does not support targeting .NET 8.0` | أمر `dotnet` في `PATH` يشير إلى نسخة أقدم | استخدم `$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe` كما في الأوامر أعلاه |
| `Jwt:SigningKey must be configured and at least 32 bytes long` | تشغيل `Tarasol.Api` ببيئة `Production` بدون تعيين `Jwt__SigningKey` | استخدم `launchSettings.json` للتطوير أو مرّر `$env:Jwt__SigningKey` في الإنتاج |
| فشل اتصال `LocalDB` عند `--seed` أو الاختبارات | خدمة `MSSQLLocalDB` متوقفة | نفّذ `sqllocaldb start MSSQLLocalDB` ثم أعد المحاولة |
| نقطة `/health` تعيد الحالة `Degraded` أو `Unhealthy` (رمز `503`) | مساحة القرص الصلب الذي يحتوي `Vault:RootPath` تجاوزت 80% أو 90% امتلاءً | حرّر مساحة على القرص أو انقل `Vault__RootPath` إلى قرص ذي سعة كافية |
| لوحة التحكم تطلب `https://localhost:5001` أو يظهر خطأ CORS | ملف `admin-panel/.env.development` يفرض عنواناً غير مضبوط في CORS | تأكد أن `VITE_API_BASE_URL=` فارغ في `.env.development` ليعمل وكيل `vite.config.ts` على منفذ `8080 -> 5000` |
