import { useCallback, useEffect, useRef, useState } from "react";
import { Eye, Palette, RefreshCw, RotateCcw, Save, ShieldAlert, Upload } from "lucide-react";
import { apiFetch, fetchPreviewImageBlob } from "../../api/client";
import { fetchDlpPolicy, saveDlpPolicy } from "../../api/adminSync";
import type { AuthorityBranding, DlpWatermarkPolicy } from "../../lib/governance";
import { useAdmin } from "../../store/AdminStore";
import { Button, Field } from "./ui";

export function BrandingStudio() {
  const { branding, executeApi, refreshBranding, notify } = useAdmin();
  const [form, setForm] = useState<AuthorityBranding>(branding);
  const [dlp, setDlp] = useState<DlpWatermarkPolicy>({
    watermarkMode: "TraceCodeOnly",
    gridTileOpacity: 0.14,
    watermarkGridDensity: "4x6",
    gridCols: 4,
    gridRows: 6,
  });
  const [uploading, setUploading] = useState(false);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const fileRef = useRef<HTMLInputElement | null>(null);
  const prevUrlRef = useRef<string | null>(null);

  useEffect(() => {
    setForm(branding);
  }, [branding]);

  useEffect(() => {
    void fetchDlpPolicy().then(setDlp);
  }, []);

  const setField = <K extends keyof AuthorityBranding>(k: K, v: AuthorityBranding[K]) => {
    setForm((prev) => ({ ...prev, [k]: v }));
  };

  const loadServerPreview = useCallback(async (draft: AuthorityBranding) => {
    setPreviewLoading(true);
    setPreviewError(null);
    try {
      const blob = await fetchPreviewImageBlob("/api/admin/config/branding/preview", {
        countryHeaderLine1: draft.countryHeaderLine1,
        ministryHeaderLineAr: draft.ministryHeaderLineAr,
        authorityNameAr: draft.authorityNameAr,
        authorityShortNameAr: draft.authorityShortNameAr,
        subUnitHeaderAr: draft.subUnitHeaderAr,
        countryHeaderEn: draft.countryHeaderEn,
        ministryHeaderEn: draft.ministryHeaderEn,
        authorityNameEn: draft.authorityNameEn,
        leftHeaderTemplateAr: draft.leftHeaderTemplateAr,
        footerAddressLineAr: draft.footerAddressLineAr,
        footerContactLineAr: draft.footerContactLineAr,
        watermarkPatternTemplate: draft.watermarkPatternTemplate,
        primaryColorHex: draft.primaryColorHex,
        deepColorHex: draft.deepColorHex,
        accentGoldHex: draft.accentGoldHex,
        logoHeightMm: draft.logoHeightMm,
        watermarkLogoOpacity: draft.watermarkLogoOpacity,
        showWatermarkLogo: draft.showWatermarkLogo,
        showEmblemInLetterhead: draft.showEmblemInLetterhead,
        showDividerLine: draft.showDividerLine,
      });
      const url = URL.createObjectURL(blob);
      if (prevUrlRef.current) URL.revokeObjectURL(prevUrlRef.current);
      prevUrlRef.current = url;
      setPreviewUrl(url);
    } catch (err) {
      setPreviewError(err instanceof Error ? err.message : "تعذر توليد المعاينة من الخادم.");
    } finally {
      setPreviewLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void loadServerPreview(form);
    }, 500);
    return () => window.clearTimeout(timer);
  }, [form, branding.logoETag, loadServerPreview]);

  useEffect(
    () => () => {
      if (prevUrlRef.current) URL.revokeObjectURL(prevUrlRef.current);
    },
    [],
  );

  const handleSave = (e: React.FormEvent) => {
    e.preventDefault();
    void executeApi(async () => {
      await apiFetch("/api/admin/config/branding", {
        method: "PUT",
        body: JSON.stringify({
          countryHeaderLine1: form.countryHeaderLine1,
          ministryHeaderLineAr: form.ministryHeaderLineAr,
          authorityNameAr: form.authorityNameAr,
          authorityShortNameAr: form.authorityShortNameAr,
          subUnitHeaderAr: form.subUnitHeaderAr,
          countryHeaderEn: form.countryHeaderEn,
          ministryHeaderEn: form.ministryHeaderEn,
          authorityNameEn: form.authorityNameEn,
          leftHeaderTemplateAr: form.leftHeaderTemplateAr,
          footerAddressLineAr: form.footerAddressLineAr,
          footerContactLineAr: form.footerContactLineAr,
          watermarkPatternTemplate: form.watermarkPatternTemplate,
          primaryColorHex: form.primaryColorHex,
          deepColorHex: form.deepColorHex,
          accentGoldHex: form.accentGoldHex,
          logoHeightMm: Number(form.logoHeightMm) || 29,
          watermarkLogoOpacity: Number(form.watermarkLogoOpacity),
          showWatermarkLogo: form.showWatermarkLogo,
          showEmblemInLetterhead: form.showEmblemInLetterhead,
          showDividerLine: form.showDividerLine,
        }),
      });
      await refreshBranding();
    }, "تحديث الهوية والترويسة المؤسسية");
  };

  const handleResetAllDefaults = () => {
    if (
      !window.confirm("هل تريد استعادة جميع نصوص الترويسة والتذييل والألوان والشعار الافتراضي؟")
    ) {
      return;
    }
    void executeApi(async () => {
      const updated = await apiFetch<AuthorityBranding>("/api/admin/config/branding/reset", {
        method: "POST",
      });
      setForm(updated);
      await refreshBranding();
      await loadServerPreview(updated);
    }, "استعادة الهوية والترويسة الافتراضية");
  };

  const handleUploadLogo = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    if (file.size > 2 * 1024 * 1024) {
      notify("حجم ملف الشعار يتجاوز 2 ميجابايت.");
      return;
    }
    setUploading(true);
    try {
      const fd = new FormData();
      fd.append("file", file);
      await executeApi(async () => {
        await apiFetch("/api/admin/config/branding/logo", {
          method: "POST",
          body: fd,
        });
        await refreshBranding();
      }, "رفع الشعار المؤسسي الجديد");
    } finally {
      setUploading(false);
      if (fileRef.current) fileRef.current.value = "";
    }
  };

  const handleResetLogo = () => {
    void executeApi(async () => {
      await apiFetch("/api/admin/config/branding/logo", { method: "DELETE" });
      await refreshBranding();
    }, "استعادة الشعار الافتراضي");
  };

  return (
    <div className="split-editor" style={{ alignItems: "start" }}>
      <form className="stack" onSubmit={handleSave}>
        <div
          className="inline-pills"
          style={{ justifyContent: "space-between", marginBottom: 4, flexWrap: "wrap", gap: 6 }}
        >
          <strong style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
            <Palette size={15} /> إعدادات الهوية والترويسة والتذييل
          </strong>
          <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
            <input
              ref={fileRef}
              type="file"
              accept=".png,.svg,image/png,image/svg+xml"
              style={{ display: "none" }}
              onChange={(ev) => void handleUploadLogo(ev)}
            />
            <Button
              type="button"
              secondary
              disabled={uploading}
              onClick={() => fileRef.current?.click()}
            >
              <Upload size={14} /> {uploading ? "جاري الرفع..." : "رفع شعار (.png / .svg)"}
            </Button>
            {branding.hasCustomLogo && (
              <Button type="button" secondary onClick={handleResetLogo}>
                <RotateCcw size={14} /> الشعار الافتراضي
              </Button>
            )}
            <Button type="button" secondary onClick={handleResetAllDefaults}>
              <RotateCcw size={14} /> استعادة الافتراضي
            </Button>
          </div>
        </div>

        <div className="form-grid-2">
          <Field label="اليمين — السطر 1 (الدولة) *">
            <input
              value={form.countryHeaderLine1}
              placeholder="مثال: اسم الدولة أو المرجعية العليا"
              onChange={(e) => setField("countryHeaderLine1", e.target.value)}
              required
            />
          </Field>
          <Field label="اليمين — السطر 2 (السطر الفرعي / اختياري)">
            <input
              value={form.ministryHeaderLineAr}
              placeholder="مثال: الإدارة العليا أو القطاع (اختياري)"
              onChange={(e) => setField("ministryHeaderLineAr", e.target.value)}
            />
          </Field>
        </div>

        <div className="form-grid-2">
          <Field label="اليمين — السطر 3 (اسم الجهة الرسمي) *">
            <input
              value={form.authorityNameAr}
              placeholder="مثال: نظام تراسل للمراسلات الإدارية"
              onChange={(e) => setField("authorityNameAr", e.target.value)}
              required
            />
          </Field>
          <Field label="الاسم المختصر (للعلامة المائية والملصقات) *">
            <input
              value={form.authorityShortNameAr}
              placeholder="مثال: تراسل"
              onChange={(e) => setField("authorityShortNameAr", e.target.value)}
              required
            />
          </Field>
        </div>

        <Field label="السطر الإضافي (الوحدة الفرعية — اختياري)">
          <input
            value={form.subUnitHeaderAr}
            placeholder="اتركه فارغاً للترويسة الثلاثية القياسية"
            onChange={(e) => setField("subUnitHeaderAr", e.target.value)}
          />
        </Field>

        <div className="form-grid-2">
          <Field label="اليسار (EN) — السطر 1">
            <input
              dir="ltr"
              value={form.countryHeaderEn}
              placeholder="Electronic Administration System"
              onChange={(e) => setField("countryHeaderEn", e.target.value)}
            />
          </Field>
          <Field label="اليسار (EN) — السطر 2 (الذهبي)">
            <input
              dir="ltr"
              value={form.ministryHeaderEn}
              placeholder=""
              onChange={(e) => setField("ministryHeaderEn", e.target.value)}
            />
          </Field>
        </div>

        <Field label="اليسار (EN) — السطر 3 (اسم الجهة بالإنجليزية)">
          <input
            dir="ltr"
            value={form.authorityNameEn}
            placeholder="Tarasol Correspondence Management System"
            onChange={(e) => setField("authorityNameEn", e.target.value)}
          />
        </Field>

        <Field label="سطر البيانات المرجعية أسفل الفاصل (سطر لكل بند)">
          <textarea
            rows={3}
            placeholder={
              "الرقم المرجعي: {{RegistryNumber}}\nالتاريخ الهجري: {{HijriDate}}\nالموافق: {{GregorianDate}}"
            }
            value={form.leftHeaderTemplateAr}
            onChange={(e) => setField("leftHeaderTemplateAr", e.target.value)}
          />
        </Field>

        <Field label="التذييل الرسمي الرئيسي">
          <input
            value={form.footerAddressLineAr}
            placeholder="مثال: وثيقة رسمية صادرة إلكترونياً عبر نظام «تراسل»"
            onChange={(e) => setField("footerAddressLineAr", e.target.value)}
          />
        </Field>

        <Field label="سطر تذييل إضافي (عنوان / اتصال — اختياري)">
          <input
            value={form.footerContactLineAr}
            placeholder="مثال: هاتف / بريد رسمي / موقع إلكتروني"
            onChange={(e) => setField("footerContactLineAr", e.target.value)}
          />
        </Field>

        <Field label="قالب العلامة المائية الأمنية (التتبع)">
          <input
            value={form.watermarkPatternTemplate}
            placeholder="مثال: {{AuthorityShortName}} | {{Username}} | {{ServerUtc}} | {{RegistryNumber}}"
            onChange={(e) => setField("watermarkPatternTemplate", e.target.value)}
          />
        </Field>

        <div className="form-grid-3">
          <Field label="اللون الأساسي (الفاصل 1)">
            <div style={{ display: "flex", gap: 6, alignItems: "center" }}>
              <input
                type="color"
                aria-label="منتقي اللون الأساسي"
                value={form.primaryColorHex}
                onChange={(e) => setField("primaryColorHex", e.target.value.toUpperCase())}
                style={{ width: 42, padding: 2, height: 34 }}
              />
              <input
                dir="ltr"
                placeholder="#0F4C4C"
                value={form.primaryColorHex}
                onChange={(e) => setField("primaryColorHex", e.target.value)}
              />
            </div>
          </Field>
          <Field label="اللون الداكن">
            <div style={{ display: "flex", gap: 6, alignItems: "center" }}>
              <input
                type="color"
                aria-label="منتقي اللون الداكن"
                value={form.deepColorHex}
                onChange={(e) => setField("deepColorHex", e.target.value.toUpperCase())}
                style={{ width: 42, padding: 2, height: 34 }}
              />
              <input
                dir="ltr"
                placeholder="#0D3A34"
                value={form.deepColorHex}
                onChange={(e) => setField("deepColorHex", e.target.value)}
              />
            </div>
          </Field>
          <Field label="اللون الذهبي (التمييز والفاصل 2)">
            <div style={{ display: "flex", gap: 6, alignItems: "center" }}>
              <input
                type="color"
                aria-label="منتقي اللون الذهبي"
                value={form.accentGoldHex}
                onChange={(e) => setField("accentGoldHex", e.target.value.toUpperCase())}
                style={{ width: 42, padding: 2, height: 34 }}
              />
              <input
                dir="ltr"
                placeholder="#C9A65B"
                value={form.accentGoldHex}
                onChange={(e) => setField("accentGoldHex", e.target.value)}
              />
            </div>
          </Field>
        </div>

        <div className="form-grid-2">
          <Field label="ارتفاع الشعار في الترويسة (مم، القياسي 27–31)">
            <input
              type="number"
              min={20}
              max={45}
              value={form.logoHeightMm}
              onChange={(e) => setField("logoHeightMm", Number(e.target.value) || 29)}
            />
          </Field>
          <Field
            label={`شفافية العلامة المائية للشعار (${Math.round(form.watermarkLogoOpacity * 100)}%)`}
          >
            <input
              type="number"
              min={0}
              max={0.2}
              step={0.01}
              value={form.watermarkLogoOpacity}
              onChange={(e) =>
                setField("watermarkLogoOpacity", Math.min(0.2, Math.max(0, Number(e.target.value))))
              }
            />
          </Field>
        </div>

        <div style={{ display: "flex", gap: 18, alignItems: "center", flexWrap: "wrap" }}>
          <label
            style={{ display: "inline-flex", alignItems: "center", gap: 6, cursor: "pointer" }}
          >
            <input
              type="checkbox"
              checked={form.showEmblemInLetterhead}
              onChange={(e) => setField("showEmblemInLetterhead", e.target.checked)}
            />
            إظهار الشعار وسط الترويسة
          </label>
          <label
            style={{ display: "inline-flex", alignItems: "center", gap: 6, cursor: "pointer" }}
          >
            <input
              type="checkbox"
              checked={form.showDividerLine}
              onChange={(e) => setField("showDividerLine", e.target.checked)}
            />
            إظهار الفاصل المزدوج أسفل الترويسة
          </label>
          <label
            style={{ display: "inline-flex", alignItems: "center", gap: 6, cursor: "pointer" }}
          >
            <input
              type="checkbox"
              checked={form.showWatermarkLogo}
              onChange={(e) => setField("showWatermarkLogo", e.target.checked)}
            />
            إظهار العلامة المائية للشعار وسط الصفحة
          </label>
        </div>

        <Button type="submit">
          <Save size={15} /> حفظ وتعميم الهوية والترويسة فوراً
        </Button>

        <div
          style={{
            marginTop: 14,
            paddingTop: 14,
            borderTop: "1px solid var(--border, #e5dec9)",
          }}
        >
          <strong
            style={{ display: "inline-flex", alignItems: "center", gap: 6, marginBottom: 10 }}
          >
            <ShieldAlert size={15} /> سياسة الوسم الجنائي ومنع التسريب
          </strong>
          <div className="form-grid-3">
            <Field label="وضع عرض البصمة على المستندات">
              <select
                value={dlp.watermarkMode}
                onChange={(e) =>
                  setDlp((p) => ({
                    ...p,
                    watermarkMode: e.target.value as DlpWatermarkPolicy["watermarkMode"],
                  }))
                }
              >
                <option value="TraceCodeOnly">الرمز الجنائي فقط (موصى به أمنياً)</option>
                <option value="TraceCodeAndName">الرمز الجنائي + اسم الموظف</option>
                <option value="MinimalFooterForExternalOfficial">تذييل رسمي مختصر</option>
              </select>
            </Field>
            <Field label={`شفافية الشبكة (${dlp.gridTileOpacity.toFixed(2)})`}>
              <input
                type="number"
                min={0.06}
                max={0.25}
                step={0.02}
                value={dlp.gridTileOpacity}
                onChange={(e) =>
                  setDlp((p) => ({
                    ...p,
                    gridTileOpacity: Math.min(0.25, Math.max(0.06, Number(e.target.value) || 0.14)),
                  }))
                }
              />
            </Field>
            <Field label="كثافة شبكة العلامة المائية">
              <select
                value={dlp.watermarkGridDensity}
                onChange={(e) => setDlp((p) => ({ ...p, watermarkGridDensity: e.target.value }))}
              >
                <option value="3x5">3 × 5</option>
                <option value="4x6">4 × 6 (القياسي)</option>
                <option value="5x7">5 × 7 (كثافة عالية)</option>
              </select>
            </Field>
          </div>
          <Button
            secondary
            type="button"
            onClick={() =>
              void executeApi(async () => {
                const updated = await saveDlpPolicy({
                  watermarkMode: dlp.watermarkMode,
                  gridTileOpacity: dlp.gridTileOpacity,
                  watermarkGridDensity: dlp.watermarkGridDensity,
                });
                setDlp(updated);
                await loadServerPreview(form);
              }, "تحديث سياسة الوسم الجنائي ومكافحة التسريب")
            }
          >
            <Save size={14} /> حفظ سياسة الحماية
          </Button>
        </div>
      </form>

      <div className="surface-card" style={{ padding: 14 }}>
        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            marginBottom: 10,
          }}
        >
          <strong style={{ display: "inline-flex", alignItems: "center", gap: 6, fontSize: 13.5 }}>
            <Eye size={15} /> معاينة حقيقية مطابقة للـ PDF المطبوع
          </strong>
          <Button
            type="button"
            secondary
            disabled={previewLoading}
            onClick={() => void loadServerPreview(form)}
          >
            <RefreshCw size={13} /> {previewLoading ? "جاري التحديث..." : "تحديث المعاينة"}
          </Button>
        </div>
        {previewError && (
          <div role="alert" className="alert danger" style={{ marginBottom: 8 }}>
            {previewError}
          </div>
        )}
        <div
          style={{
            background: "#f3f1ea",
            border: "1px solid var(--border, #e5dec9)",
            borderRadius: 8,
            padding: 10,
            minHeight: 520,
            display: "grid",
            placeItems: "center",
          }}
        >
          {previewUrl ? (
            <img
              src={previewUrl}
              alt="معاينة PDF الرسمية المطابقة للمطبوع"
              style={{
                width: "100%",
                height: "auto",
                borderRadius: 4,
                boxShadow: "0 4px 18px rgba(0,0,0,0.12)",
                background: "#fff",
              }}
            />
          ) : (
            <span style={{ color: "var(--muted-foreground)", fontSize: 13 }}>
              {previewLoading ? "جاري توليد المعاينة من الخادم..." : "لا توجد معاينة بعد."}
            </span>
          )}
        </div>
      </div>
    </div>
  );
}
