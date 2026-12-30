import { useState } from "react";
import { Building2, CheckCircle2, KeyRound, ShieldCheck, Sparkles, Upload } from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { BrandLockup } from "../brand/Emblem";
import { evaluatePasswordStrength } from "../../lib/governance";
import { ApiError, apiFetch } from "../../api/client";

export function SetupWizard() {
  const { signIn, refreshSetupStatus, serverHijriDate, notify } = useAdmin();
  const [authorityNameAr, setAuthorityNameAr] = useState("");
  const [authorityShortNameAr, setAuthorityShortNameAr] = useState("");
  const [countryAr, setCountryAr] = useState("منظومة الإدارة الإلكترونية");
  const [logoBase64, setLogoBase64] = useState<string | null>(null);
  const [departmentCode, setDepartmentCode] = useState("DEP-IT");
  const [departmentNameAr, setDepartmentNameAr] = useState("الإدارة العامة لتقنية المعلومات");
  const [adminFullNameAr, setAdminFullNameAr] = useState("");
  const [adminEmployeeNumber, setAdminEmployeeNumber] = useState("EMP-0001");
  const [adminUsername, setAdminUsername] = useState("admin.sys1");
  const [adminPassword, setAdminPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [installStarterTemplates, setInstallStarterTemplates] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const handleLogoFile = (e: React.ChangeEvent<HTMLInputElement>) => {
    const f = e.target.files?.[0];
    if (!f) return;
    if (f.size > 512 * 1024) {
      setError("حجم ملف الشعار يجب ألا يتجاوز 512 كيلوبايت.");
      return;
    }
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === "string") {
        setLogoBase64(reader.result);
      }
    };
    reader.readAsDataURL(f);
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError("");
    if (adminPassword !== confirmPassword) {
      setError("تأكيد كلمة المرور غير متطابق.");
      return;
    }
    if (!evaluatePasswordStrength(adminPassword)) {
      setError("يجب أن لا تقل كلمة المرور عن 6 خانات.");
      return;
    }

    setBusy(true);
    try {
      await apiFetch("/api/setup/initialize", {
        method: "POST",
        body: JSON.stringify({
          authorityNameAr: authorityNameAr.trim(),
          authorityShortNameAr: authorityShortNameAr.trim() || "تراسل",
          countryAr: countryAr.trim() || "منظومة الإدارة الإلكترونية",
          logoBase64,
          departmentCode: departmentCode.trim() || "DEP-IT",
          departmentNameAr: departmentNameAr.trim(),
          adminFullNameAr: adminFullNameAr.trim(),
          adminEmployeeNumber: adminEmployeeNumber.trim(),
          adminUsername: adminUsername.trim(),
          adminPassword,
          jobTitleAr: "مدير تقنية المعلومات وأمن النظام",
          installStarterTemplates,
        }),
      });
      await refreshSetupStatus();
      await signIn(adminUsername.trim(), adminPassword);
      notify("تم إكمال التأسيس الأول للنظام بنجاح — مرحباً بكم في تراسل");
    } catch (err) {
      setError(
        err instanceof ApiError
          ? err.message
          : "تعذر إتمام التأسيس الأول — تحقق من الاتصال بالخادم.",
      );
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="login-screen" style={{ paddingBlock: 32, overflowY: "auto" }}>
      <div
        className="login-card"
        style={{
          maxWidth: 740,
          width: "min(94vw, 740px)",
          textAlign: "right",
        }}
      >
        <div
          style={{
            display: "flex",
            alignItems: "center",
            justifyContent: "space-between",
            marginBottom: 20,
          }}
        >
          <BrandLockup />
          <span className="badge success">
            <Sparkles size={13} /> التأسيس الأول للنظام · Zero-Seed
          </span>
        </div>

        <h1 style={{ fontSize: 22, marginBottom: 6 }}>معالج التأسيس المؤسسي الأول</h1>
        <p style={{ color: "var(--text-muted)", marginBottom: 20, fontSize: 13.5 }}>
          لم يتم تهيئة هذه النسخة بعد (السنة الهجرية الحالية: {serverHijriDate} هـ). أدخل هوية
          المؤسسة وحساب مسؤول تقنية المعلومات الأول للانطلاق دون أي بيانات مفروضة.
        </p>

        {error && (
          <div className="alert danger" style={{ marginBottom: 16 }}>
            <ShieldCheck size={18} />
            <span>{error}</span>
          </div>
        )}

        <form onSubmit={submit} style={{ display: "grid", gap: 16 }}>
          <div className="form-grid">
            <label className="field">
              <span>الاسم الرسمي للجهة أو المؤسسة *</span>
              <input
                required
                placeholder="مثال: الجهة أو المؤسسة"
                value={authorityNameAr}
                onChange={(e) => setAuthorityNameAr(e.target.value)}
              />
            </label>
            <label className="field">
              <span>الاسم المختصر للترويسة</span>
              <input
                placeholder="مثال: تراسل"
                value={authorityShortNameAr}
                onChange={(e) => setAuthorityShortNameAr(e.target.value)}
              />
            </label>
            <label className="field">
              <span>الدولة / المرجعية العليا</span>
              <input value={countryAr} onChange={(e) => setCountryAr(e.target.value)} />
            </label>
            <label className="field">
              <span>شعار المؤسسة (اختياري — PNG/SVG)</span>
              <label
                style={{
                  display: "inline-flex",
                  alignItems: "center",
                  gap: 8,
                  cursor: "pointer",
                  padding: "8px 12px",
                  border: "1px dashed var(--border)",
                  borderRadius: 8,
                  fontSize: 12.5,
                }}
              >
                <Upload size={14} />
                {logoBase64 ? "تم اختيار الشعار ✓" : "اختر ملف شعار أو اعتمد الشعار الافتراضي"}
                <input
                  type="file"
                  accept="image/png,image/jpeg,image/svg+xml"
                  onChange={handleLogoFile}
                  hidden
                />
              </label>
            </label>
          </div>

          <hr style={{ borderColor: "var(--border)" }} />

          <div className="form-grid">
            <label className="field">
              <span>
                <Building2 size={13} /> رمز الإدارة الأولى *
              </span>
              <input
                required
                dir="ltr"
                value={departmentCode}
                onChange={(e) => setDepartmentCode(e.target.value)}
              />
            </label>
            <label className="field">
              <span>اسم الإدارة الأولى (تقنية المعلومات) *</span>
              <input
                required
                value={departmentNameAr}
                onChange={(e) => setDepartmentNameAr(e.target.value)}
              />
            </label>
            <label className="field">
              <span>الاسم الكامل لمسؤول النظام *</span>
              <input
                required
                placeholder="الاسم الثلاثي"
                value={adminFullNameAr}
                onChange={(e) => setAdminFullNameAr(e.target.value)}
              />
            </label>
            <label className="field">
              <span>الرقم الوظيفي *</span>
              <input
                required
                dir="ltr"
                value={adminEmployeeNumber}
                onChange={(e) => setAdminEmployeeNumber(e.target.value)}
              />
            </label>
            <label className="field">
              <span>اسم الدخول (Username) *</span>
              <input
                required
                dir="ltr"
                value={adminUsername}
                onChange={(e) => setAdminUsername(e.target.value)}
              />
            </label>
            <label className="field">
              <span>
                <KeyRound size={13} /> كلمة المرور (6 خانات على الأقل) *
              </span>
              <input
                required
                type="password"
                dir="ltr"
                minLength={6}
                placeholder="حروف أو أرقام أو خليط..."
                value={adminPassword}
                onChange={(e) => setAdminPassword(e.target.value)}
              />
            </label>
            <label className="field">
              <span>تأكيد كلمة المرور *</span>
              <input
                required
                type="password"
                dir="ltr"
                minLength={6}
                placeholder="أعد إدخال كلمة المرور..."
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
              />
            </label>
          </div>

          <label
            style={{
              display: "flex",
              alignItems: "center",
              gap: 10,
              background: "var(--bg-soft)",
              padding: "10px 14px",
              borderRadius: 10,
              cursor: "pointer",
              fontSize: 13,
            }}
          >
            <input
              type="checkbox"
              checked={installStarterTemplates}
              onChange={(e) => setInstallStarterTemplates(e.target.checked)}
            />
            <span>
              تثبيت الأدوار الوظيفية المقترحة وسياسات SLA وقوائم التصنيف الأولية (قابلة للتعديل أو
              الحذف بالكامل لاحقاً)
            </span>
          </label>

          <button
            className="btn"
            type="submit"
            disabled={busy}
            style={{ justifyContent: "center" }}
          >
            <CheckCircle2 size={16} />
            {busy ? "جاري تأسيس النظام..." : "اعتماد التأسيس الأول والدخول لبوابة الحوكمة"}
          </button>
        </form>
      </div>
    </div>
  );
}
