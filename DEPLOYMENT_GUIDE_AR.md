# دليل نشر نظام «تراسل» في بيئة الإنتاج (Windows Server + IIS + SQL Server + LAN)

> **قاعدة أمنية أساسية:** لا يحتوي المستودع ولا حزمة النشر على أي كلمة مرور أو مفتاح تشفير. تُولَّد جميع مفاتيح الإنتاج عشوائياً على السيرفر أثناء التثبيت فقط، وتُحفظ بصلاحيات NTFS مقيّدة.

---

## 1. المتطلبات الأساسية على السيرفر (Windows Server 2019 / 2022)

1. **IIS (Internet Information Services)** مع تفعيل ميزة **WebSocket Protocol** (ضمن Application Development).
2. **.NET 8 ASP.NET Core Hosting Bundle** (لا يُشترط تثبيت .NET على أجهزة الموظفين لأن المثبّت ذاتي الاحتواء).
3. **IIS URL Rewrite Module 2.1**.
4. **IIS Application Request Routing (ARR) 3.0** (مع تفعيل Proxy — يقوم السكربت بذلك تلقائياً).
5. **SQL Server 2019 أو 2022** (نسخة Standard/Enterprise أو Express) مع أداة `sqlcmd`.
6. **قرص بيانات مخصّص** مثل `D:\TarasolData` (أو أي مسار تحدده وقت التثبيت) لمجلدات `Vault` و`Staging` و`Backups`، إضافةً إلى مجلد شبكي معزول (NAS / جهاز آخر) للنسخة الثانية من الباك أب.

---

## 2. بنية النشر المعتمدة (نفس النطاق والعنوان — Same-Origin)

- موقع **`TarasolAdmin`** (واجهة الويب الثابتة في `C:\inetpub\TarasolAdmin`) يستقبل اتصالات الشبكة الداخلية على منفذ **443 (HTTPS)** (أو 80 في وضع HTTP الاختياري).
- يعيد **IIS URL Rewrite + ARR** توجيه المسارات التالية داخلياً إلى **`TarasolApi`** (`http://127.0.0.1:5000` غير مكشوف للشبكة):
  - `/api/*` ← نقاط API
  - `/hubs/*` ← إشعارات SignalR الفورية (WebSockets)
  - `/health*` ← فحص الجاهزية
- **ميزة هذه البنية:** كوكي التحديث `HttpOnly + SameSite=Strict` يعمل ككوكي من نفس المصدر (First-Party) دون تعقيد CORS عبر نطاقات مختلفة، ويظل العزل الثلاثي بين `admin/` و`api/` و`WPF` محفوظاً بالكامل. يعالج الخادم ترويسة `X-ARR-SSL` (من `127.0.0.1` فقط) وترويسات `X-Forwarded-*` ليبقى `Request.IsHttps` صحيحاً (`Secure` على الكوكي) ويسجل عنوان IP الحقيقي لجهاز الموظف.

### تنبيه أمني مهم حول HTTPS مقابل HTTP على الشبكة الداخلية (LAN)
- **الموصى به بشدة: HTTPS** (إما شهادة داخلية AD CS أو شهادة موقّعة ذاتياً عبر `-GenerateSelfSignedCert` مع توزيع ملف `Tarasol-RootCert.cer` على أجهزة الموظفين).
- **وضع HTTP فقط (`-AllowHttpOnly`):** متاح فقط إن تعذّر إصدار شهادة مؤقتاً؛ يعمل الكوكي (`Secure` يتكيّف عبر `Request.IsHttps`) وSignalR (`ws://`) تقنياً، لكنه **يُرسل كلمات المرور ورموز JWT وSigning PIN بنص مكشوف على الشبكة الداخلية** ويتيح اعتراضها. لا يُستخدم للبيانات الحساسة إلا كحل مؤقت.

---

## 3. بناء حزمة النشر (على جهاز البناء)

شغّل الأمر التالي من PowerShell لبناء حزمة جاهزة وخالية من الأسرار داخل `Tarasol\dist-release\`:

```powershell
Set-Location ".\Tarasol\backend\deploy"
.\Build-ProductionPackage.ps1 -Version "2.0.0"
```

محتويات الحزمة الناتجة:
- `api/` — الخادم الخلفي (`Release`) مع `web.config` الإنتاجي
- `admin/` — لوحة الإدارة المبنية كملفات ثابتة SPA مع `index.html` و`web.config` و`config.json`
- `deploy/` — سكربتات `iis/` و`sql/` و`backup/`
- `client/TarasolDesktop-Setup-2.0.0.exe` — مثبّت أجهزة الموظفين (Self-Contained `win-x64` لا يتطلب .NET يدوياً)
- `DEPLOYMENT_GUIDE_AR.md` — هذا الدليل

---

## 4. التثبيت الأول على السيرفر

انسخ مجلد `dist-release\` إلى السيرفر، ثم انسخ:
- محتوى `api\` ← `C:\inetpub\TarasolApi\`
- محتوى `admin\` ← `C:\inetpub\TarasolAdmin\`

افتح PowerShell **كمسؤول (Run as Administrator)** وشغّل `deploy\iis\Deploy-TarasolServer.ps1`:

### أ) الخيار الموصى به (HTTPS بشهادة موقّعة ذاتياً + SQL مصادقة Windows + نسخ NAS)
```powershell
cd "<مسار-الحزمة>\deploy\iis"
.\Deploy-TarasolServer.ps1 `
    -SiteHostName "tarasol.local" `
    -DataRoot "D:\TarasolData" `
    -SqlServerInstance "localhost" `
    -DatabaseName "TarasolDb" `
    -SqlAuthMode "Windows" `
    -NasBackupRoot "\\NAS-SERVER\TarasolBackups" `
    -GenerateSelfSignedCert
```
- **إن كنت تستخدم شهادة AD CS أو شهادة تجارية:** استبدل `-GenerateSelfSignedCert` بالوسيط `-CertThumbprint "<THUMBPRINT>"`.
- **إن كنت تستخدم SQL Login (بدل Windows Auth):** استخدم `-SqlAuthMode "SqlLogin" -SqlUser "TarasolDbAdmin"` (سيطلب كلمة المرور بشكل مخفي ولا يخزنها في سجل الأوامر).
- **إن كنت تستخدم وضع HTTP مؤقتاً بدون شهادة (LAN فقط):** استبدل `-GenerateSelfSignedCert` بالوسيط `-AllowHttpOnly` (سيظهر تحذير أمني صريح).

### ما ينفّذه السكربت تلقائياً
1. يفحص `AspNetCoreModuleV2` و`URL Rewrite` ويفعّل WebSockets وARR Proxy.
2. يُنشئ مجلدات `Vault` و`Staging` و`Backups` داخل `-DataRoot` ويضبط صلاحيات NTFS لـ `IIS AppPool\TarasolApiPool`.
3. **يولّد مفاتيح الإنتاج عشوائياً على السيرفر** (`Jwt:SigningKey`، `Vault:MasterKeyBase64`، `Security:QrHmacSecret`) داخل `C:\inetpub\TarasolApi\appsettings.Production.json` ويقفل صلاحياته على `SYSTEM` و`Administrators` و`TarasolApiPool` فقط. *(لا تُستبدل المفاتيح عند إعادة التشغيل أو التحديث!)*
4. ينشئ موقع `TarasolApi` الداخلي على `127.0.0.1:5000` وموقع `TarasolAdmin` العام على `443` (أو `80`).
5. يطبق قواعد جدار الحماية (فتح `443`/`80` على `Domain,Private`، وحجب منفذ `1433` الوارد).
6. ينشئ قاعدة البيانات (`00_init_database.sql`)، يطبق هجرات EF Core (`--seed` فقط — **صفر مستخدمين**)، يطبق صلاحيات وزندات الحماية غير القابلة للتعديل وعروض التقارير (`01_audit_permissions_and_views.sql`)، وعند اختيار مصادقة Windows على SQL محلي يمنح `IIS AppPool\TarasolApiPool` صلاحيات التشغيل مع الحفاظ على `DENY UPDATE/DELETE` لسجلات التدقيق والتوقيعات. *(إذا كان SQL Server على جهاز مستقل بمصادقة Windows، امنح حساب الخادم `DOMAIN\SERVER$` الصلاحيات نفسها، أو استخدم `-SqlAuthMode "SqlLogin"` بحساب مقيّد.)*
7. يجدول مهام النسخ الاحتياطي الموحّد 3-2-1 في **Windows Task Scheduler** (`FULL` يومياً 02:00، `Differential` كل 6 ساعات، `Log` كل 15 دقيقة، و`OffSite` أسبوعياً الأربعاء 23:00 عند تمرير `-NasBackupRoot`). *(ملاحظة: سكربت `run-unified-backup.ps1` يعمل بمصادقة Windows `-E` تحت حساب `SYSTEM`؛ في حال كان SQL Server بعيداً أو يقبل SQL Login فقط، امنح حساب الخدمة صلاحية `db_backupoperator` أو عدّل السكربت محلياً على السيرفر لاستخدام اعتماد محمي بـ DPAPI.)*

> **مهم جداً:** احفظ نسخة احتياطية مشفّرة من ملف `C:\inetpub\TarasolApi\appsettings.Production.json` في خزنة خارجية (خاصةً مفتاح `Vault:MasterKeyBase64`) — فقدانه يمنع فك تشفير المرفقات المؤرشفة!

### تفعيل البداية الأولى
1. افتح `https://tarasol.local` (أو الرابط الذي اخترته) من المتصفح.
2. تحقق من `https://tarasol.local/health/ready` و`https://tarasol.local/api/setup/status`.
3. أكمل **معالج التأسيس الأول** لإنشاء اسم الجهة وحساب مسؤول تقنية المعلومات (يُنصح بإنشاء حساب مسؤول IT ثانٍ لتفعيل اعتماد Maker-Checker الكامل).
4. *(إن استخدمت `-GenerateSelfSignedCert`):* ثبّت ملف `D:\TarasolData\Tarasol-RootCert.cer` داخل `Trusted Root Certification Authorities` على أجهزة الموظفين (أو وزّعه via GPO).

---

## 5. تثبيت تطبيق الموظفين على أجهزة الشبكة الداخلية

### أ) تثبيت تفاعلي (ملف `TarasolDesktop-Setup-2.0.0.exe`)
- انسخ `client\TarasolDesktop-Setup-2.0.0.exe` إلى الجهاز وشغّله (لا يحتاج تثبيت .NET مسبقاً).
- عند الخطوة **«إعداد عنوان خادم نظام تراسل»** أدخل الرابط الفعلي للسيرفر (مثل `https://tarasol.local` أو `http://192.168.1.50`).
- يكتب المثبّت العنوان داخل `appsettings.json` وينشئ اختصار سطح المكتب وقائمة ابدأ وأداة الإزالة.

### ب) تثبيت صامت عبر GPO أو SCCM
```powershell
TarasolDesktop-Setup-2.0.0.exe /VERYSILENT /SERVERURL="https://tarasol.local"
```
- *(اختيارياً)* لتغيير عنوان السيرفر لاحقاً لجميع الأجهزة دون إعادة التثبيت، اضبط قيمة السجل `HKLM:\SOFTWARE\Policies\Tarasol\ApiBaseUrl` عبر GPO (لها أولوية أعلى من `appsettings.json`).

---

## 6. النسخ الاحتياطي والاستعادة وتمرين التعافي (DR)

### تشغيل نسخة احتياطية فورية يدوياً
```powershell
C:\inetpub\...\deploy\backup\run-unified-backup.ps1 `
    -JobType "FULL" `
    -SqlServerInstance "localhost" `
    -DatabaseName "TarasolDb" `
    -VaultPath "D:\TarasolData\Vault" `
    -LocalBackupRoot "D:\TarasolData\Backups" `
    -NasBackupRoot "\\NAS-SERVER\TarasolBackups"
```
تولّد كل نسخة مجلداً يحوي: ملف `.bak`، أرشيف `FileVault-*.zip`، وملف `backup-manifest.json` ببصمات `SHA-256`.

### التحقق من سلامة النسخة (DR Drill)
```powershell
.\restore-dr-verify.ps1 `
    -BackupDirectory "D:\TarasolData\Backups\FULL\<timestamp>" `
    -SqlServerInstance "localhost"
```

### خطوات الاستعادة الكاملة عند الكارثة
1. أوقف مجمّعات IIS (`TarasolApiPool` و`TarasolAdminPool`).
2. استعد آخر نسخة `FULL` باستخدام `RESTORE DATABASE [TarasolDb] FROM DISK = ... WITH NORECOVERY, REPLACE;` ثم آخر `Differential` (`WITH NORECOVERY`) ثم سلسلة `LOG` (`WITH RECOVERY`).
3. فكّ ضغط ملف `FileVault-*.zip` الموافق إلى `D:\TarasolData\Vault`.
4. تأكد من استعادة `appsettings.Production.json` الأصلي (المحتوي على نفس `Vault:MasterKeyBase64`).
5. أعد تشغيل مجمّعات IIS وتحقق من `/health/ready` وتنزيل مرفق قديم للتحقق من سلامة فك التشفير.

---

## 7. التحديث إلى إصدار جديد والتراجع (Rollback)

### التحديث
```powershell
.\Update-TarasolServer.ps1 `
    -NewApiSource "<مسار-الحزمة-الجديدة>\api" `
    -NewAdminSource "<مسار-الحزمة-الجديدة>\admin" `
    -SqlServerInstance "localhost" `
    -DatabaseName "TarasolDb" `
    -DataRoot "D:\TarasolData" `
    -HealthUrl "https://tarasol.local/health/ready" `
    -NasBackupRoot "\\NAS-SERVER\TarasolBackups"
```
يقوم السكربت تلقائياً بأخذ نسخة احتياطية كاملة أولاً، حفظ لقطة تراجع `D:\TarasolData\Rollback-<timestamp>`، تحديث الملفات مع **الحفاظ على `appsettings.Production.json` و`web.config` و`config.json`**، تطبيق الهجرات (`--seed`)، إعادة التشغيل، وفحص `/health/ready`.

### التراجع
1. أوقف `TarasolApiPool` و`TarasolAdminPool`.
2. أعد نسخ محتويات `D:\TarasolData\Rollback-<timestamp>\api` و`admin` إلى `C:\inetpub\...`.
3. إن كان التحديث قد عدّل مخطط قاعدة البيانات بشكل غير متوافق، استعد نسخة `FULL` المأخوذة في الخطوة الأولى.
4. أعد تشغيل المجمّعين.

---

## 8. استكشاف الأخطاء الشائعة

- **خطأ 502.5 عند فتح `/api/setup/status`:** تأكد من تثبيت .NET 8 Hosting Bundle، ومراجعة Event Viewer أو تفعيل `stdoutLogEnabled="true"` مؤقتاً في `C:\inetpub\TarasolApi\web.config` فقط للتشخيص (ثم إعادته إلى `false`).
- **فشل الإشعارات الفورية (SignalR):** تأكد من تفعيل ميزة **WebSocket Protocol** في IIS ومن تفعيل ARR Proxy.
- **صفحة بيضاء أو 404 عند تحديث الصفحة في لوحة الإدارة:** تأكد من تثبيت **IIS URL Rewrite 2.1** ووجود `web.config` و`index.html` في `C:\inetpub\TarasolAdmin`.
- **حالة `/health` تعيد `503`:** تحقق من أن المساحة الحرة على قرص `D:\TarasolData` أعلى من العتبة الحرجة (90% افتراضياً — قابلة للضبط عبر `Ops.DiskWarningPercent`/`Ops.DiskCriticalPercent`).
- **تطبيق الموظفين لا يتصل:** راجع `appsettings.json` بجوار `Tarasol.Desktop.Wpf.exe` وتأكد من عدم وجود قاعدة GPO تتجاوز العنوان، ومن السماح بمنفذ `443` (أو `80`) في جدار الحماية.
