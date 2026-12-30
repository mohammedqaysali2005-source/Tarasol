import { useCallback, useEffect, useRef, useState } from "react";
import { Eye, FileText, Plus, RefreshCw, Save, Tag, Trash2 } from "lucide-react";
import { apiFetch, fetchPreviewImageBlob } from "../../api/client";
import type { LabelTemplateRef, LetterTemplateRef } from "../../lib/governance";
import { useAdmin } from "../../store/AdminStore";
import { Badge, Button, Field } from "./ui";

const LETTER_PLACEHOLDERS = [
  "{{RegistryNumber}}",
  "{{RecipientTitle}}",
  "{{HijriDate}}",
  "{{GregorianDate}}",
  "{{Subject}}",
  "{{Department}}",
];

const ZPL_PLACEHOLDERS = [
  "{{RegistryNumber}}",
  "{{Subject}}",
  "{{Department}}",
  "{{HijriDate}}",
  "{{GregorianDate}}",
  "{{QrPayload}}",
  "{{AuthorityShortName}}",
];

export function LettersAndLabelsStudio() {
  const { data, branding, serverHijriDate, executeApi } = useAdmin();
  const [subTab, setSubTab] = useState<"letters" | "labels">("letters");

  // Letter Template state
  const [selectedLetterId, setSelectedLetterId] = useState<string | "new">("new");
  const [code, setCode] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [categoryAr, setCategoryAr] = useState("صادر رسمي");
  const [bodyTemplate, setBodyTemplate] = useState(
    "الأخ/ {{RecipientTitle}} المحترم\nتحية طيبة وبعد،،،\nبالإشارة إلى الموضوع أعلاه ({{Subject}})...",
  );
  const [footerText, setFooterText] = useState("");
  const [showBarcode, setShowBarcode] = useState(true);
  const [requiresSeal, setRequiresSeal] = useState(false);

  // Label Template state
  const [selectedLabelId, setSelectedLabelId] = useState<string | "new">("new");
  const [lblCode, setLblCode] = useState("");
  const [lblNameAr, setLblNameAr] = useState("");
  const [widthMm, setWidthMm] = useState(50);
  const [heightMm, setHeightMm] = useState(25);
  const [dpi, setDpi] = useState(203);
  const [zplTemplate, setZplTemplate] = useState(
    "^XA\n^CI28\n^PW400\n^LL200\n^FO18,14^A0N,22,22^FD{{AuthorityShortName}} - {{RegistryNumber}}^FS\n^FO18,44^BY2,2,48^BCN,48,Y,N,N^FD{{RegistryNumber}}^FS\n^FO280,14^BQN,2,3^FDQA,{{QrPayload}}^FS\n^XZ",
  );
  const [lblIsDefault, setLblIsDefault] = useState(false);

  const letterInitRef = useRef(false);
  const labelInitRef = useRef(false);
  const prevLetterUrlRef = useRef<string | null>(null);
  const [letterPreviewUrl, setLetterPreviewUrl] = useState<string | null>(null);
  const [letterPreviewLoading, setLetterPreviewLoading] = useState(false);
  const [letterPreviewError, setLetterPreviewError] = useState<string | null>(null);

  const loadLetterPreview = useCallback(async () => {
    setLetterPreviewLoading(true);
    setLetterPreviewError(null);
    try {
      const blob = await fetchPreviewImageBlob("/api/admin/config/letter-templates/preview", {
        nameAr,
        bodyTemplate,
        footerText,
        showBarcodeByDefault: showBarcode,
        requiresOfficialSeal: requiresSeal,
      });
      const url = URL.createObjectURL(blob);
      if (prevLetterUrlRef.current) URL.revokeObjectURL(prevLetterUrlRef.current);
      prevLetterUrlRef.current = url;
      setLetterPreviewUrl(url);
    } catch (err) {
      setLetterPreviewError(err instanceof Error ? err.message : "تعذر توليد معاينة قالب الخطاب.");
    } finally {
      setLetterPreviewLoading(false);
    }
  }, [nameAr, bodyTemplate, footerText, showBarcode, requiresSeal]);

  useEffect(() => {
    if (subTab !== "letters") return;
    const t = window.setTimeout(() => {
      void loadLetterPreview();
    }, 550);
    return () => window.clearTimeout(t);
  }, [subTab, loadLetterPreview, branding.logoETag]);

  useEffect(
    () => () => {
      if (prevLetterUrlRef.current) URL.revokeObjectURL(prevLetterUrlRef.current);
    },
    [],
  );

  useEffect(() => {
    if (!letterInitRef.current && selectedLetterId === "new") {
      const first = data.letterTemplates[0];
      if (first) {
        letterInitRef.current = true;
        loadLetter(first);
      }
    }
  }, [data.letterTemplates, selectedLetterId]);

  useEffect(() => {
    if (!labelInitRef.current && selectedLabelId === "new") {
      const first = data.labelTemplates[0];
      if (first) {
        labelInitRef.current = true;
        loadLabel(first);
      }
    }
  }, [data.labelTemplates, selectedLabelId]);

  const loadLetter = (tpl: LetterTemplateRef) => {
    setSelectedLetterId(tpl.id);
    setCode(tpl.code);
    setNameAr(tpl.nameAr);
    setCategoryAr(tpl.categoryAr);
    setBodyTemplate(tpl.bodyTemplate);
    setFooterText(tpl.defaultFooterText ?? tpl.footerText ?? "");
    setShowBarcode(tpl.showBarcodeByDefault);
    setRequiresSeal(tpl.requiresOfficialSeal);
  };

  const resetNewLetter = () => {
    setSelectedLetterId("new");
    setCode(`TPL-${String(data.letterTemplates.length + 1).padStart(3, "0")}`);
    setNameAr("");
    setCategoryAr("صادر رسمي");
    setBodyTemplate("الأخ/ {{RecipientTitle}} المحترم\nتحية طيبة وبعد،،،\n");
    setFooterText(branding.authorityNameAr);
    setShowBarcode(true);
    setRequiresSeal(false);
  };

  const saveLetter = (e: React.FormEvent) => {
    e.preventDefault();
    if (selectedLetterId === "new") {
      void executeApi(async () => {
        const created = await apiFetch<LetterTemplateRef>("/api/admin/config/letter-templates", {
          method: "POST",
          body: JSON.stringify({
            code,
            nameAr,
            categoryAr,
            bodyTemplate,
            footerText,
            defaultFooterText: footerText,
            showBarcodeByDefault: showBarcode,
            requiresOfficialSeal: requiresSeal,
          }),
        });
        setSelectedLetterId(created.id);
      }, "إنشاء قالب خطاب رسمي");
    } else {
      void executeApi(
        () =>
          apiFetch(`/api/admin/config/letter-templates/${selectedLetterId}`, {
            method: "PUT",
            body: JSON.stringify({
              nameAr,
              categoryAr,
              bodyTemplate,
              footerText,
              defaultFooterText: footerText,
              showBarcodeByDefault: showBarcode,
              requiresOfficialSeal: requiresSeal,
              isActive: true,
            }),
          }),
        "تحديث قالب الخطاب",
      );
    }
  };

  const deleteLetter = (id: string) => {
    void executeApi(async () => {
      await apiFetch(`/api/admin/config/letter-templates/${id}`, { method: "DELETE" });
      resetNewLetter();
    }, "حذف قالب الخطاب");
  };

  const loadLabel = (tpl: LabelTemplateRef) => {
    setSelectedLabelId(tpl.id);
    setLblCode(tpl.code);
    setLblNameAr(tpl.nameAr);
    setWidthMm(tpl.widthMm);
    setHeightMm(tpl.heightMm);
    setDpi(tpl.dpi);
    setZplTemplate(tpl.zplTemplate);
    setLblIsDefault(tpl.isDefault);
  };

  const resetNewLabel = () => {
    setSelectedLabelId("new");
    setLblCode("LBL-60X30");
    setLblNameAr("ملصق حراري 60×30 مم");
    setWidthMm(60);
    setHeightMm(30);
    setDpi(203);
    setLblIsDefault(false);
  };

  const saveLabel = (e: React.FormEvent) => {
    e.preventDefault();
    if (selectedLabelId === "new") {
      void executeApi(async () => {
        const created = await apiFetch<LabelTemplateRef>("/api/admin/config/label-templates", {
          method: "POST",
          body: JSON.stringify({
            code: lblCode,
            nameAr: lblNameAr,
            widthMm,
            heightMm,
            dpi,
            zplTemplate,
            isDefault: lblIsDefault,
          }),
        });
        setSelectedLabelId(created.id);
      }, "إنشاء قالب ملصق ZPL");
    } else {
      void executeApi(
        () =>
          apiFetch(`/api/admin/config/label-templates/${selectedLabelId}`, {
            method: "PUT",
            body: JSON.stringify({
              nameAr: lblNameAr,
              widthMm,
              heightMm,
              dpi,
              zplTemplate,
              isDefault: lblIsDefault,
              isActive: true,
            }),
          }),
        "تحديث قالب ملصق ZPL",
      );
    }
  };

  const deleteLabel = (id: string) => {
    void executeApi(async () => {
      await apiFetch(`/api/admin/config/label-templates/${id}`, { method: "DELETE" });
      resetNewLabel();
    }, "حذف قالب الملصق");
  };

  return (
    <div className="stack">
      <div className="inline-pills">
        <button
          className={subTab === "letters" ? "active" : ""}
          onClick={() => setSubTab("letters")}
        >
          <FileText size={14} /> قوالب الخطابات الرسمية ({data.letterTemplates.length})
        </button>
        <button className={subTab === "labels" ? "active" : ""} onClick={() => setSubTab("labels")}>
          <Tag size={14} /> قوالب ملصقات ZPL الحرارية ({data.labelTemplates.length})
        </button>
      </div>

      {subTab === "letters" ? (
        <div className="split-editor" style={{ alignItems: "start" }}>
          <form className="stack" onSubmit={saveLetter}>
            <div style={{ display: "flex", gap: 6, flexWrap: "wrap", alignItems: "center" }}>
              {data.letterTemplates.map((t) => (
                <button
                  key={t.id}
                  type="button"
                  className={selectedLetterId === t.id ? "btn" : "btn secondary"}
                  style={{ padding: "4px 10px", fontSize: 12 }}
                  onClick={() => loadLetter(t)}
                >
                  {t.nameAr}
                </button>
              ))}
              <Button type="button" secondary onClick={resetNewLetter}>
                <Plus size={14} /> قالب جديد
              </Button>
            </div>

            <div className="form-grid-3">
              <Field label="رمز القالب *">
                <input
                  dir="ltr"
                  placeholder="مثال: TPL-004"
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                  disabled={selectedLetterId !== "new"}
                  required
                />
              </Field>
              <Field label="اسم القالب *">
                <input
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                  placeholder="مثال: خطاب إحالة رسمي"
                  required
                />
              </Field>
              <Field label="التصنيف">
                <input
                  placeholder="مثال: صادر رسمي / تعميم"
                  value={categoryAr}
                  onChange={(e) => setCategoryAr(e.target.value)}
                />
              </Field>
            </div>

            <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
              {LETTER_PLACEHOLDERS.map((ph) => (
                <button
                  key={ph}
                  type="button"
                  className="btn secondary"
                  style={{ padding: "2px 8px", fontSize: 11, fontFamily: "monospace" }}
                  onClick={() =>
                    setBodyTemplate(
                      (prev) =>
                        `${prev}${prev && !prev.endsWith(" ") && !prev.endsWith("\n") ? " " : ""}${ph}`,
                    )
                  }
                >
                  + {ph}
                </button>
              ))}
            </div>

            <Field label="نص القالب الأساسي *">
              <textarea
                rows={8}
                value={bodyTemplate}
                onChange={(e) => setBodyTemplate(e.target.value)}
                required
              />
            </Field>

            <Field label="التوقيع والتذييل الافتراضي">
              <input
                placeholder="مثال: وتقبلوا خالص التحية والتقدير،،،"
                value={footerText}
                onChange={(e) => setFooterText(e.target.value)}
              />
            </Field>

            <div style={{ display: "flex", gap: 18, flexWrap: "wrap" }}>
              <label style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
                <input
                  type="checkbox"
                  checked={showBarcode}
                  onChange={(e) => setShowBarcode(e.target.checked)}
                />
                تضمين رمز التحقق QR والباركود افتراضياً
              </label>
              <label style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
                <input
                  type="checkbox"
                  checked={requiresSeal}
                  onChange={(e) => setRequiresSeal(e.target.checked)}
                />
                يتطلب الختم الرسمي
              </label>
            </div>

            <div style={{ display: "flex", gap: 8 }}>
              <Button type="submit">
                <Save size={14} />{" "}
                {selectedLetterId === "new" ? "إنشاء القالب في قاعدة البيانات" : "حفظ التعديلات"}
              </Button>
              {selectedLetterId !== "new" && (
                <Button type="button" secondary onClick={() => deleteLetter(selectedLetterId)}>
                  <Trash2 size={14} /> حذف القالب
                </Button>
              )}
            </div>
          </form>

          <div className="surface-card" style={{ padding: 14 }}>
            <div
              style={{
                display: "flex",
                justifyContent: "space-between",
                alignItems: "center",
                marginBottom: 8,
              }}
            >
              <strong
                style={{ display: "inline-flex", alignItems: "center", gap: 6, fontSize: 13 }}
              >
                <Eye size={14} /> معاينة حقيقية لقالب {code || "جديد"} (PDF)
              </strong>
              <Button
                type="button"
                secondary
                disabled={letterPreviewLoading}
                onClick={() => void loadLetterPreview()}
              >
                <RefreshCw size={13} /> {letterPreviewLoading ? "جاري التحديث..." : "تحديث"}
              </Button>
            </div>
            {letterPreviewError && (
              <div role="alert" className="alert danger" style={{ marginBottom: 8 }}>
                {letterPreviewError}
              </div>
            )}
            <div
              style={{
                background: "#f3f1ea",
                border: "1px solid var(--border, #e5dec9)",
                borderRadius: 8,
                padding: 8,
                minHeight: 460,
                display: "grid",
                placeItems: "center",
              }}
            >
              {letterPreviewUrl ? (
                <img
                  src={letterPreviewUrl}
                  alt={`معاينة قالب الخطاب ${code || "جديد"}`}
                  style={{
                    width: "100%",
                    height: "auto",
                    borderRadius: 4,
                    boxShadow: "0 4px 16px rgba(0,0,0,0.12)",
                    background: "#fff",
                  }}
                />
              ) : (
                <span style={{ color: "var(--muted-foreground)", fontSize: 12.5 }}>
                  {letterPreviewLoading ? "جاري توليد المعاينة..." : "لا توجد معاينة بعد."}
                </span>
              )}
            </div>
          </div>
        </div>
      ) : (
        <div className="split-editor" style={{ alignItems: "start" }}>
          <form className="stack" onSubmit={saveLabel}>
            <div style={{ display: "flex", gap: 6, flexWrap: "wrap", alignItems: "center" }}>
              {data.labelTemplates.map((t) => (
                <button
                  key={t.id}
                  type="button"
                  className={selectedLabelId === t.id ? "btn" : "btn secondary"}
                  style={{ padding: "4px 10px", fontSize: 12 }}
                  onClick={() => loadLabel(t)}
                >
                  {t.nameAr} {t.isDefault ? "★" : ""}
                </button>
              ))}
              <Button type="button" secondary onClick={resetNewLabel}>
                <Plus size={14} /> مقاس ملصق جديد
              </Button>
            </div>

            <div className="form-grid-2">
              <Field label="رمز المقاس *">
                <input
                  dir="ltr"
                  placeholder="مثال: LBL-60X30"
                  value={lblCode}
                  onChange={(e) => setLblCode(e.target.value)}
                  disabled={selectedLabelId !== "new"}
                  required
                />
              </Field>
              <Field label="الاسم بالعربية *">
                <input
                  placeholder="مثال: ملصق حراري 60×30 مم"
                  value={lblNameAr}
                  onChange={(e) => setLblNameAr(e.target.value)}
                  required
                />
              </Field>
            </div>

            <div className="form-grid-3">
              <Field label="العرض (مم)">
                <input
                  type="number"
                  min={10}
                  max={300}
                  value={widthMm}
                  onChange={(e) => setWidthMm(Number(e.target.value))}
                  required
                />
              </Field>
              <Field label="الارتفاع (مم)">
                <input
                  type="number"
                  min={10}
                  max={300}
                  value={heightMm}
                  onChange={(e) => setHeightMm(Number(e.target.value))}
                  required
                />
              </Field>
              <Field label="DPI">
                <input
                  type="number"
                  min={100}
                  max={1200}
                  value={dpi}
                  onChange={(e) => setDpi(Number(e.target.value))}
                  required
                />
              </Field>
            </div>

            <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
              {ZPL_PLACEHOLDERS.map((ph) => (
                <button
                  key={ph}
                  type="button"
                  className="btn secondary"
                  style={{ padding: "2px 8px", fontSize: 11, fontFamily: "monospace" }}
                  onClick={() =>
                    setZplTemplate((prev) => {
                      const snippet = `^FO20,160^FD${ph}^FS`;
                      const xzIdx = prev.toUpperCase().lastIndexOf("^XZ");
                      if (xzIdx >= 0) {
                        return `${prev.slice(0, xzIdx).trimEnd()}\n${snippet}\n${prev.slice(xzIdx)}`;
                      }
                      return `${prev}\n${snippet}`;
                    })
                  }
                >
                  + {ph}
                </button>
              ))}
            </div>

            <Field label="كود ZPL الكامل *">
              <textarea
                rows={8}
                dir="ltr"
                style={{ fontFamily: "monospace", textAlign: "left" }}
                value={zplTemplate}
                onChange={(e) => setZplTemplate(e.target.value)}
                required
              />
            </Field>

            <label style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
              <input
                type="checkbox"
                checked={lblIsDefault}
                onChange={(e) => setLblIsDefault(e.target.checked)}
              />
              تعيين كقالب افتراضي لطباعة الباركود الحراري
            </label>

            <div style={{ display: "flex", gap: 8 }}>
              <Button type="submit">
                <Save size={14} />{" "}
                {selectedLabelId === "new" ? "إنشاء قالب الملصق" : "حفظ قالب الملصق"}
              </Button>
              {selectedLabelId !== "new" && (
                <Button type="button" secondary onClick={() => deleteLabel(selectedLabelId)}>
                  <Trash2 size={14} /> حذف القالب
                </Button>
              )}
            </div>
          </form>

          <div className="surface-card" style={{ padding: 16 }}>
            <strong style={{ display: "block", marginBottom: 8 }}>
              معاينة بطاقة الملصق الحراري
            </strong>
            <Badge tone="gold">
              {lblCode || "LBL-CUSTOM"} · {widthMm}×{heightMm}mm @ {dpi} DPI
            </Badge>
            <div
              style={{
                marginTop: 14,
                border: "1.5px dashed #0f172a",
                borderRadius: 8,
                padding: 14,
                background: "#fff",
                maxWidth: 340,
              }}
            >
              <div
                style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}
              >
                <div>
                  <div style={{ fontWeight: 700, fontSize: 13 }}>
                    {branding.authorityShortNameAr}
                  </div>
                  <div style={{ fontFamily: "monospace", fontSize: 12 }}>OUT-1448-00042</div>
                </div>
                <div
                  style={{
                    width: 44,
                    height: 44,
                    border: "2px solid #111827",
                    display: "grid",
                    placeItems: "center",
                    fontSize: 10,
                    fontFamily: "monospace",
                  }}
                >
                  QR
                </div>
              </div>
              <div
                style={{
                  marginTop: 10,
                  height: 28,
                  background:
                    "repeating-linear-gradient(90deg, #111 0 2px, #fff 2px 4px, #111 4px 7px, #fff 7px 9px)",
                }}
              />
              <div style={{ fontSize: 11, color: "#475569", marginTop: 6 }}>
                {serverHijriDate} هـ | {branding.subUnitHeaderAr}
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
