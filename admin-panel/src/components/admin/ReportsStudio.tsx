import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  ArrowDown,
  ArrowUp,
  BarChart3,
  CheckCircle2,
  Eye,
  Plus,
  RefreshCw,
  RotateCcw,
  Save,
  Trash2,
} from "lucide-react";
import { apiFetch, fetchPreviewImageBlob } from "../../api/client";
import type {
  AdminReportConfig,
  ReportColumnConfig,
  ReportSignOffBlock,
} from "../../lib/governance";
import { useAdmin } from "../../store/AdminStore";
import { Badge, Button, Field } from "./ui";

export function ReportsStudio() {
  const { data, executeApi } = useAdmin();
  const [groupFilter, setGroupFilter] = useState("الكل");
  const [search, setSearch] = useState("");
  const [selectedCode, setSelectedCode] = useState("RPT-01");

  const [titleAr, setTitleAr] = useState("");
  const [descriptionAr, setDescriptionAr] = useState("");
  const [customSubtitleAr, setCustomSubtitleAr] = useState("");
  const [pageOrientation, setPageOrientation] = useState<"Auto" | "Portrait" | "Landscape">("Auto");
  const [useAuthorityLetterhead, setUseAuthorityLetterhead] = useState(true);
  const [isActive, setIsActive] = useState(true);
  const [columns, setColumns] = useState<ReportColumnConfig[]>([]);
  const [signOffs, setSignOffs] = useState<ReportSignOffBlock[]>([]);
  const [allowedRoles, setAllowedRoles] = useState<string[]>([]);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const prevUrlRef = useRef<string | null>(null);

  const groups = useMemo(() => {
    const uniq = Array.from(new Set(data.reportConfigs.map((r) => r.groupNameAr)));
    return ["الكل", ...uniq];
  }, [data.reportConfigs]);

  const filteredReports = useMemo(() => {
    return data.reportConfigs.filter(
      (r) =>
        (groupFilter === "الكل" || r.groupNameAr === groupFilter) &&
        (!search.trim() ||
          `${r.reportCode} ${r.titleAr} ${r.descriptionAr}`
            .toLowerCase()
            .includes(search.trim().toLowerCase())),
    );
  }, [data.reportConfigs, groupFilter, search]);

  const currentReport: AdminReportConfig | undefined = useMemo(
    () => data.reportConfigs.find((r) => r.reportCode === selectedCode) ?? data.reportConfigs[0],
    [data.reportConfigs, selectedCode],
  );

  useEffect(() => {
    if (!currentReport) return;
    setSelectedCode(currentReport.reportCode);
    setTitleAr(currentReport.titleAr);
    setDescriptionAr(currentReport.descriptionAr);
    setCustomSubtitleAr(currentReport.customSubtitleAr ?? "");
    setPageOrientation(currentReport.pageOrientation ?? "Auto");
    setUseAuthorityLetterhead(currentReport.useAuthorityLetterhead);
    setIsActive(currentReport.isActive);

    try {
      const parsedCols = currentReport.columnsConfigJson
        ? (JSON.parse(currentReport.columnsConfigJson) as ReportColumnConfig[])
        : currentReport.defaultColumns;
      setColumns(
        parsedCols.length > 0
          ? [...parsedCols].sort((a, b) => a.order - b.order)
          : currentReport.defaultColumns,
      );
    } catch {
      setColumns(currentReport.defaultColumns);
    }

    try {
      const parsedSigns = currentReport.signOffBlocksJson
        ? (JSON.parse(currentReport.signOffBlocksJson) as ReportSignOffBlock[])
        : [];
      setSignOffs(parsedSigns);
    } catch {
      setSignOffs([]);
    }

    try {
      const parsedRoles = currentReport.allowedRoleCodesJson
        ? (JSON.parse(currentReport.allowedRoleCodesJson) as string[])
        : [];
      setAllowedRoles(parsedRoles);
    } catch {
      setAllowedRoles([]);
    }
  }, [currentReport]);

  const moveCol = (idx: number, dir: -1 | 1) => {
    const target = idx + dir;
    if (target < 0 || target >= columns.length) return;
    const copy = [...columns];
    const [item] = copy.splice(idx, 1);
    if (!item) return;
    copy.splice(target, 0, item);
    setColumns(copy.map((c, i) => ({ ...c, order: i })));
  };

  const toggleRole = (roleCode: string) => {
    setAllowedRoles((prev) =>
      prev.includes(roleCode) ? prev.filter((x) => x !== roleCode) : [...prev, roleCode],
    );
  };

  const loadPreview = useCallback(async () => {
    if (!currentReport) return;
    setPreviewLoading(true);
    setPreviewError(null);
    try {
      const blob = await fetchPreviewImageBlob(
        `/api/admin/config/reports/${currentReport.reportCode}/preview`,
        {
          titleAr,
          descriptionAr,
          pageOrientation,
          useAuthorityLetterhead,
          customSubtitleAr: customSubtitleAr.trim() || null,
          columnsConfigJson: JSON.stringify(columns.map((c, idx) => ({ ...c, order: idx }))),
          signOffBlocksJson: signOffs.length > 0 ? JSON.stringify(signOffs.slice(0, 3)) : null,
        },
      );
      const url = URL.createObjectURL(blob);
      if (prevUrlRef.current) URL.revokeObjectURL(prevUrlRef.current);
      prevUrlRef.current = url;
      setPreviewUrl(url);
    } catch (err) {
      setPreviewError(err instanceof Error ? err.message : "تعذر توليد معاينة التقرير.");
    } finally {
      setPreviewLoading(false);
    }
  }, [
    currentReport,
    titleAr,
    descriptionAr,
    pageOrientation,
    useAuthorityLetterhead,
    customSubtitleAr,
    columns,
    signOffs,
  ]);

  useEffect(() => {
    if (!currentReport) return;
    const t = window.setTimeout(() => {
      void loadPreview();
    }, 550);
    return () => window.clearTimeout(t);
  }, [currentReport, loadPreview]);

  useEffect(
    () => () => {
      if (prevUrlRef.current) URL.revokeObjectURL(prevUrlRef.current);
    },
    [],
  );

  const resetReportDefaults = () => {
    if (!currentReport) return;
    if (
      !window.confirm(`هل تريد استعادة الإعدادات الافتراضية للتقرير ${currentReport.reportCode}؟`)
    ) {
      return;
    }
    void executeApi(async () => {
      await apiFetch(`/api/admin/config/reports/${currentReport.reportCode}/reset`, {
        method: "POST",
      });
    }, `استعادة الإعدادات الافتراضية للتقرير ${currentReport.reportCode}`);
  };

  const saveCustomization = (e: React.FormEvent) => {
    e.preventDefault();
    if (!currentReport) return;

    void executeApi(
      () =>
        apiFetch(`/api/admin/config/reports/${currentReport.reportCode}`, {
          method: "PUT",
          body: JSON.stringify({
            titleAr,
            descriptionAr,
            pageOrientation,
            useAuthorityLetterhead,
            customSubtitleAr: customSubtitleAr.trim() || null,
            columnsConfigJson: JSON.stringify(columns.map((c, idx) => ({ ...c, order: idx }))),
            signOffBlocksJson: signOffs.length > 0 ? JSON.stringify(signOffs.slice(0, 3)) : null,
            allowedRoleCodesJson: allowedRoles.length > 0 ? JSON.stringify(allowedRoles) : null,
            isActive,
          }),
        }),
      `حفظ تخصيص التقرير ${currentReport.reportCode}`,
    );
  };

  return (
    <div className="split-editor" style={{ alignItems: "start" }}>
      <div className="stack">
        <div className="form-grid-2" style={{ gap: 8 }}>
          <Field label="بحث في التقارير">
            <input
              placeholder="بحث برمز التقرير أو العنوان..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </Field>
          <Field label="تصنيف التقرير">
            <select
              aria-label="تصنيف التقرير"
              value={groupFilter}
              onChange={(e) => setGroupFilter(e.target.value)}
            >
              {groups.map((g) => (
                <option key={g} value={g}>
                  {g}
                </option>
              ))}
            </select>
          </Field>
        </div>

        <div style={{ maxHeight: 540, overflowY: "auto", display: "grid", gap: 6 }}>
          {filteredReports.map((r) => (
            <button
              key={r.reportCode}
              type="button"
              onClick={() => setSelectedCode(r.reportCode)}
              style={{
                textAlign: "right",
                padding: "10px 12px",
                borderRadius: 8,
                border:
                  selectedCode === r.reportCode
                    ? "1.5px solid var(--primary)"
                    : "1px solid var(--border)",
                background: selectedCode === r.reportCode ? "var(--secondary)" : "var(--card)",
                cursor: "pointer",
              }}
            >
              <div
                style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}
              >
                <strong style={{ fontSize: 13 }}>{r.titleAr}</strong>
                <Badge tone={r.requiresAdminApp ? "gold" : "primary"}>{r.reportCode}</Badge>
              </div>
              <small style={{ color: "var(--muted-foreground)", display: "block", marginTop: 2 }}>
                {r.groupNameAr} · {r.pageOrientation} · {r.isActive ? "نشط" : "معطل"}
              </small>
            </button>
          ))}
        </div>
      </div>

      {currentReport ? (
        <form className="stack surface-card" style={{ padding: 16 }} onSubmit={saveCustomization}>
          <div
            style={{
              display: "flex",
              justifyContent: "space-between",
              alignItems: "center",
              flexWrap: "wrap",
              gap: 8,
            }}
          >
            <strong style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
              <BarChart3 size={16} /> تخصيص {currentReport.reportCode}: {currentReport.titleAr}
            </strong>
            <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
              <Button type="button" secondary onClick={resetReportDefaults}>
                <RotateCcw size={14} /> استعادة الافتراضي
              </Button>
              <Button type="submit">
                <Save size={14} /> حفظ تخصيص التقرير
              </Button>
            </div>
          </div>

          <div className="form-grid-2">
            <Field label="عنوان التقرير">
              <input
                value={titleAr}
                placeholder="أدخل عنوان التقرير الرسمي..."
                onChange={(e) => setTitleAr(e.target.value)}
                required
              />
            </Field>
            <Field label="اتجاه الطباعة (PDF)">
              <select
                value={pageOrientation}
                onChange={(e) =>
                  setPageOrientation(e.target.value as "Auto" | "Portrait" | "Landscape")
                }
              >
                <option value="Auto">تلقائي حسب الأعمدة (Auto)</option>
                <option value="Portrait">عمودي (Portrait A4)</option>
                <option value="Landscape">أفقي (Landscape A4)</option>
              </select>
            </Field>
          </div>

          <Field label="العنوان الفرعي المخصّص أسفل الترويسة">
            <input
              value={customSubtitleAr}
              onChange={(e) => setCustomSubtitleAr(e.target.value)}
              placeholder="اختياري — يحل محل الوصف الافتراضي عند التصدير"
            />
          </Field>

          <Field label="الوصف الوظيفي">
            <input
              value={descriptionAr}
              placeholder="وصف مختصر لمحتوى التقرير والغرض منه..."
              onChange={(e) => setDescriptionAr(e.target.value)}
            />
          </Field>

          <div style={{ display: "flex", gap: 18, flexWrap: "wrap" }}>
            <label style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
              <input
                type="checkbox"
                checked={useAuthorityLetterhead}
                onChange={(e) => setUseAuthorityLetterhead(e.target.checked)}
              />
              طباعة الترويسة والشعار الكامل
            </label>
            <label style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
              <input
                type="checkbox"
                checked={isActive}
                onChange={(e) => setIsActive(e.target.checked)}
              />
              التقرير متاح ومفعّل
            </label>
          </div>

          <div className="stack" style={{ gap: 6 }}>
            <strong>الأعمدة والترتيب والمسميات ({columns.length})</strong>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>عرض</th>
                    <th>اسم العمود الظاهر</th>
                    <th>الوزن النسبي</th>
                    <th>ترتيب</th>
                  </tr>
                </thead>
                <tbody>
                  {columns.map((col, idx) => (
                    <tr key={col.key}>
                      <td>
                        <input
                          type="checkbox"
                          aria-label={`إظهار عمود ${col.labelAr}`}
                          checked={col.visible}
                          onChange={(e) =>
                            setColumns((prev) =>
                              prev.map((c, i) =>
                                i === idx ? { ...c, visible: e.target.checked } : c,
                              ),
                            )
                          }
                        />
                      </td>
                      <td>
                        <input
                          aria-label={`اسم عمود ${col.key}`}
                          placeholder="اسم العمود الظاهر..."
                          value={col.labelAr}
                          onChange={(e) =>
                            setColumns((prev) =>
                              prev.map((c, i) =>
                                i === idx ? { ...c, labelAr: e.target.value } : c,
                              ),
                            )
                          }
                        />
                      </td>
                      <td style={{ width: 90 }}>
                        <input
                          type="number"
                          aria-label={`الوزن النسبي لعمود ${col.labelAr}`}
                          step="0.2"
                          min="0.5"
                          max="4"
                          value={col.widthWeight}
                          onChange={(e) =>
                            setColumns((prev) =>
                              prev.map((c, i) =>
                                i === idx ? { ...c, widthWeight: Number(e.target.value) || 1 } : c,
                              ),
                            )
                          }
                        />
                      </td>
                      <td style={{ width: 90 }}>
                        <div style={{ display: "flex", gap: 4 }}>
                          <button
                            type="button"
                            className="btn secondary"
                            style={{ padding: "2px 6px" }}
                            disabled={idx === 0}
                            onClick={() => moveCol(idx, -1)}
                          >
                            <ArrowUp size={13} />
                          </button>
                          <button
                            type="button"
                            className="btn secondary"
                            style={{ padding: "2px 6px" }}
                            disabled={idx === columns.length - 1}
                            onClick={() => moveCol(idx, 1)}
                          >
                            <ArrowDown size={13} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="stack" style={{ gap: 6 }}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
              <strong>كتل التواقيع والاعتماد أسفل التقرير (حتى 3)</strong>
              {signOffs.length < 3 && (
                <Button
                  type="button"
                  secondary
                  onClick={() =>
                    setSignOffs((prev) => [
                      ...prev,
                      {
                        titleAr:
                          prev.length === 0
                            ? "أعده"
                            : prev.length === 1
                              ? "راجعه"
                              : "يُعتمد / المدير العام",
                        subtitleAr: "",
                      },
                    ])
                  }
                >
                  <Plus size={13} /> إضافة كتلة توقيع
                </Button>
              )}
            </div>
            {signOffs.map((s, idx) => (
              <div key={idx} style={{ display: "flex", gap: 8, alignItems: "center" }}>
                <input
                  value={s.titleAr}
                  aria-label={`صفة كتلة التوقيع ${idx + 1}`}
                  placeholder="الصفة (مثلاً: أعده)"
                  onChange={(e) =>
                    setSignOffs((prev) =>
                      prev.map((x, i) => (i === idx ? { ...x, titleAr: e.target.value } : x)),
                    )
                  }
                />
                <input
                  value={s.subtitleAr ?? ""}
                  aria-label={`الاسم أو الوظيفة لكتلة التوقيع ${idx + 1}`}
                  placeholder="الاسم / الوظيفة (اختياري)"
                  onChange={(e) =>
                    setSignOffs((prev) =>
                      prev.map((x, i) => (i === idx ? { ...x, subtitleAr: e.target.value } : x)),
                    )
                  }
                />
                <Button
                  type="button"
                  secondary
                  onClick={() => setSignOffs((prev) => prev.filter((_, i) => i !== idx))}
                >
                  <Trash2 size={13} />
                </Button>
              </div>
            ))}
          </div>

          <div className="stack" style={{ gap: 6 }}>
            <strong>الأدوار المصرح لها (اتركها فارغة للسماح وفق الصلاحية العامة فقط)</strong>
            <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
              {data.roleTemplates.map((role) => {
                const active = allowedRoles.includes(role.roleCode);
                return (
                  <button
                    key={role.id}
                    type="button"
                    className={active ? "btn" : "btn secondary"}
                    style={{ padding: "4px 10px", fontSize: 12 }}
                    onClick={() => toggleRole(role.roleCode)}
                  >
                    {active && <CheckCircle2 size={12} />} {role.nameAr}
                  </button>
                );
              })}
            </div>
          </div>

          <div
            style={{
              marginTop: 12,
              paddingTop: 12,
              borderTop: "1px solid var(--border, #e5dec9)",
            }}
          >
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
                <Eye size={14} /> معاينة حقيقية للتقرير (مطابقة للـ PDF المطبوع)
              </strong>
              <Button
                type="button"
                secondary
                disabled={previewLoading}
                onClick={() => void loadPreview()}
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
                padding: 8,
                minHeight: 260,
                display: "grid",
                placeItems: "center",
              }}
            >
              {previewUrl ? (
                <img
                  src={previewUrl}
                  alt={`معاينة التقرير ${currentReport.reportCode}`}
                  style={{
                    width: "100%",
                    height: "auto",
                    borderRadius: 4,
                    boxShadow: "0 4px 16px rgba(0,0,0,0.1)",
                    background: "#fff",
                  }}
                />
              ) : (
                <span style={{ color: "var(--muted-foreground)", fontSize: 12.5 }}>
                  {previewLoading
                    ? "جاري توليد المعاينة..."
                    : "اضغط تحديث المعاينة لعرض الشكل الفعلي."}
                </span>
              )}
            </div>
          </div>
        </form>
      ) : (
        <div className="surface-card" style={{ padding: 20 }}>
          جاري تحميل قائمة التقارير...
        </div>
      )}
    </div>
  );
}
