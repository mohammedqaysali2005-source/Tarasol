# دليل التحديث التلقائي وتوقيع حزم تطبيق الموظفين (Velopack + IIS)

## 1. معمارية التحديث داخل الشبكة الداخلية (دون إنترنت)
- تُستضاف ملفات التحديث (`Setup.exe`، `*-full.nupkg`، `*-delta.nupkg`، `releases.win.json`) في **`D:\TarasolData\Updates\`**.
- تُعرض عبر المجلد الافتراضي **`https://<server>/updates/`** ضمن نفس موقع IIS (`TarasolAdmin` على المنفذ `443`) دون فتح منفذ جديد.
- يضمن [web.config](../admin-panel/public/web.config):
  - إضافة نوع MIME للامتداد **`.nupkg`** (`application/octet-stream`) لتجنب خطأ IIS `404.3`.
  - استثناء مسار **`^updates(/.*)?$`** من قاعدة `SpaFallback`.
  - تعطيل الكاش على ملفات `.json` و`.sha256` حتى يصل كل إصدار جديد فوراً لجميع الأجهزة.
- عنوان الخادم وإعدادات الموظف تُحفظ في **`%LocalAppData%\Tarasol\client-settings.json`** و**`notification-prefs.json`** (خارج مجلد Velopack `current\`)، فتبقى محفوظة تماماً بعد كل تحديث.

## 2. متطلبات توقيع الحزم (Code Signing)
> **تحذير أمني:** يُمنع وضع أي مفتاح خاص (`.pfx`/`.key`) أو كلمة مرور شهادة داخل المستودع أو داخل السكربتات.

لتفادي تحذيرات Windows SmartScreen وضمان سلامة الحزم التنفيذية في الإنتاج:
1. **الشهادة المطلوبة:**
   - إما شهادة **OV/EV Code Signing** معتمدة (PFX أو Token/HSM أو Azure Trusted Signing)،
   - أو في بيئة LAN معزولة: شهادة **Code Signing داخلية** صادرة من **Active Directory Certificate Services (AD CS)**، مع نشر شهادة الجذر (Root CA) والشهادة في **Trusted Root** و**Trusted Publishers** على أجهزة الموظفين عبر **GPO**.
2. **أداة التوقيع على جهاز البناء فقط:**
   - تثبيت **Windows SDK** (لتوفير `signtool.exe`).
   - تثبيت أداة Velopack مرة واحدة فقط أثناء تجهيز جهاز البناء: `dotnet tool install --global vpk`.
3. **تمرير التوقيع عبر متغيرات البيئة فقط:**
   ```powershell
   $env:TARASOL_SIGN_PFX = "C:\SecureVault\tarasol-codesign.pfx"
   $env:TARASOL_SIGN_PASSWORD = "<يُدخل يدوياً أو من خزنة أسرار>"
   # اختياري عند وجود خادم طابع زمني داخلي أو إنترنت على جهاز البناء فقط:
   # $env:TARASOL_SIGN_TIMESTAMP_URL = "http://timestamp.digicert.com"
   ```
   - في الشبكات المعزولة تماماً دون خادم طابع زمني داخلي، اترك `TARASOL_SIGN_TIMESTAMP_URL` فارغاً حتى لا يفشل التوقيع، لكن لاحظ أن صلاحية التوقيع تنتهي حينئذ بانتهاء صلاحية الشهادة.
4. **متى يتم التوقيع:** يوقّع `vpk pack` كل الملفات التنفيذية الداخلية (`Tarasol.Desktop.Wpf.exe` و`Update.exe` و`Setup.exe`) تلقائياً عند تمرير `--signParams`.

## 3. نشر إصدار جديد
```powershell
.\backend\deploy\Publish-DesktopUpdate.ps1 `
    -Version "2.3.1" `
    -ReleaseNotesAr "إصلاحات أمنية وتحسين سرعة الطباعة." `
    -MinSupportedVersion "2.3.0" `
    -UpdatesRoot "D:\TarasolData\Updates" `
    -ArchiveRoot "D:\TarasolData\Updates-Archive"
```
للتحديث التلقائي الفوري لإعدادات الخادم (`Client.LatestVersion` و`Client.MinSupportedVersion` و`Client.ReleaseNotesAr` و`Client.AllowDowngrade=false`)، مرّر أيضاً `-ApiBaseUrl "https://<server>"` و`-AdminBearerToken "<token>"`، أو عدّلها من لوحة التحكم (**الإعدادات ← تحديثات تطبيق الموظفين**).

## 4. الرجوع إلى إصدار سابق (Rollback)
يحتفظ السكربت بنسخة من كل إصدار منشور داخل `Updates-Archive\<version>\`. للتراجع إلى إصدار سليم سابق:
```powershell
.\backend\deploy\Publish-DesktopUpdate.ps1 `
    -RollbackTo "2.3.0" `
    -UpdatesRoot "D:\TarasolData\Updates" `
    -ArchiveRoot "D:\TarasolData\Updates-Archive"
```
يعيد السكربت نشر ملفات الإصدار `2.3.0` وفهرس `releases.win.json` المحفوظ، ويضبط (أو يطلب ضبط) `Client.LatestVersion=2.3.0` و`Client.MinSupportedVersion=2.3.0` و`Client.AllowDowngrade=true` لكي تسمح التطبيقات بالتراجع بأمان.
