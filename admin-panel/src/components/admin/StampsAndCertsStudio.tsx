import { useEffect, useState } from "react";
import { Award, KeyRound, Plus, RefreshCw, ShieldAlert, Stamp, Trash2, Upload } from "lucide-react";
import { apiFetch, getApiBaseUrl, getAuthSession } from "../../api/client";
import type { AdminSignatureProfileRef, OfficialStampRef } from "../../lib/governance";
import { useAdmin } from "../../store/AdminStore";
import { Badge, Button, CardTitle, Empty, Field, Modal } from "./ui";

const CERT_STATUS_META: Record<
  number,
  { label: string; tone: "success" | "warning" | "danger" | "neutral" }
> = {
  0: { label: "قيد التهيئة", tone: "neutral" },
  1: { label: "نشطة ومفعلة", tone: "success" },
  2: { label: "مقفلة (PIN)", tone: "danger" },
  3: { label: "معلقة إدارياً", tone: "warning" },
  4: { label: "مسحوبة نهائياً", tone: "danger" },
};

function AuthImage({ path, alt, className }: { path: string; alt: string; className?: string }) {
  const [blobUrl, setBlobUrl] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    let currentUrl: string | null = null;
    const token = getAuthSession()?.accessToken;
    fetch(`${getApiBaseUrl()}${path}`, {
      headers: token ? { Authorization: `Bearer ${token}` } : undefined,
    })
      .then((r) => (r.ok ? r.blob() : null))
      .then((b) => {
        if (!active || !b) return;
        currentUrl = URL.createObjectURL(b);
        setBlobUrl(currentUrl);
      })
      .catch(() => {
        // Preview unavailable when offline
      });

    return () => {
      active = false;
      if (currentUrl) URL.revokeObjectURL(currentUrl);
    };
  }, [path]);

  if (!blobUrl) {
    return (
      <div
        className={className}
        style={{
          width: 46,
          height: 46,
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
        }}
        aria-label={alt}
      >
        <Stamp size={22} />
      </div>
    );
  }
  return (
    <img
      src={blobUrl}
      alt={alt}
      className={className}
      style={{ width: 46, height: 46, objectFit: "contain", borderRadius: 6 }}
    />
  );
}

export function StampsAndCertsStudio() {
  const { data, executeApi, refreshData } = useAdmin();
  const [subTab, setSubTab] = useState<"stamps" | "certs">("stamps");

  // New Stamp Modal
  const [showStampModal, setShowStampModal] = useState(false);
  const [stampCode, setStampCode] = useState("");
  const [stampNameAr, setStampNameAr] = useState("");
  const [stampDeptId, setStampDeptId] = useState("");
  const [stampFile, setStampFile] = useState<File | null>(null);

  // Cert Action Modals
  const [pinTarget, setPinTarget] = useState<AdminSignatureProfileRef | null>(null);
  const [newTempPin, setNewTempPin] = useState("");
  const [revokeTarget, setRevokeTarget] = useState<AdminSignatureProfileRef | null>(null);
  const [revokeReason, setRevokeReason] = useState("");
  const [renewTarget, setRenewTarget] = useState<AdminSignatureProfileRef | null>(null);
  const [renewTempPin, setRenewTempPin] = useState("");

  const openNewStamp = () => {
    setStampCode(`STAMP-${String(data.stamps.length + 1).padStart(3, "0")}`);
    setStampNameAr("");
    setStampDeptId("");
    setStampFile(null);
    setShowStampModal(true);
  };

  const submitNewStamp = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!stampFile) return;

    const fd = new FormData();
    fd.append("code", stampCode.trim());
    fd.append("nameAr", stampNameAr.trim());
    if (stampDeptId) fd.append("departmentId", stampDeptId);
    fd.append("file", stampFile);

    const ok = await executeApi(
      () =>
        apiFetch("/api/admin/signatures/stamps", {
          method: "POST",
          body: fd,
        }),
      "رفع واعتماد الختم الرسمي",
    );
    if (ok) {
      setShowStampModal(false);
      await refreshData();
    }
  };

  const toggleStampActive = async (s: OfficialStampRef) => {
    await executeApi(
      () =>
        apiFetch(`/api/admin/signatures/stamps/${s.id}`, {
          method: "PUT",
          body: JSON.stringify({
            nameAr: s.nameAr,
            departmentId: s.departmentId ?? null,
            isActive: !s.isActive,
          }),
        }),
      s.isActive ? `تعطيل الختم ${s.nameAr}` : `تفعيل الختم ${s.nameAr}`,
    );
  };

  const deleteStamp = async (s: OfficialStampRef) => {
    await executeApi(
      () =>
        apiFetch(`/api/admin/signatures/stamps/${s.id}`, {
          method: "DELETE",
        }),
      `حذف الختم ${s.nameAr}`,
    );
  };

  const submitPinReset = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pinTarget) return;
    const ok = await executeApi(
      () =>
        apiFetch(`/api/admin/signatures/users/${pinTarget.userId}/reset-pin`, {
          method: "POST",
          body: JSON.stringify({ temporaryPin: newTempPin.trim() }),
        }),
      `إعادة تعيين رمز PIN وفك قفل شهادة ${pinTarget.username}`,
    );
    if (ok) {
      setPinTarget(null);
      setNewTempPin("");
      await refreshData();
    }
  };

  const submitRevoke = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!revokeTarget) return;
    const ok = await executeApi(
      () =>
        apiFetch(`/api/admin/signatures/users/${revokeTarget.userId}/revoke`, {
          method: "POST",
          body: JSON.stringify({ reasonAr: revokeReason.trim() }),
        }),
      `سحب الشهادة الرقمية للمستخدم ${revokeTarget.username}`,
    );
    if (ok) {
      setRevokeTarget(null);
      setRevokeReason("");
      await refreshData();
    }
  };

  const renewCertificate = (p: AdminSignatureProfileRef) => {
    setRenewTarget(p);
    setRenewTempPin("");
  };

  const submitRenewCertificate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!renewTarget) return;
    const ok = await executeApi(
      () =>
        apiFetch(`/api/admin/signatures/users/${renewTarget.userId}/renew`, {
          method: "POST",
          body: JSON.stringify({ temporaryPin: renewTempPin.trim() }),
        }),
      `تجديد الشهادة الرقمية (${renewTarget.username})`,
    );
    if (ok) {
      setRenewTarget(null);
      setRenewTempPin("");
      await refreshData();
    }
  };

  return (
    <div style={{ paddingTop: 12 }}>
      <div
        className="inline-pills"
        style={{ justifyContent: "space-between", alignItems: "center" }}
      >
        <div style={{ display: "flex", gap: 8 }}>
          <button
            className={subTab === "stamps" ? "active" : ""}
            onClick={() => setSubTab("stamps")}
          >
            <Stamp size={14} /> مكتبة الأختام الرسمية ({data.stamps.length})
          </button>
          <button className={subTab === "certs" ? "active" : ""} onClick={() => setSubTab("certs")}>
            <Award size={14} /> الشهادات الرقمية الصادرة ({data.signatureProfiles.length})
          </button>
        </div>
        {subTab === "stamps" && (
          <Button onClick={openNewStamp}>
            <Plus size={14} /> إضافة ختم رسمي
          </Button>
        )}
      </div>

      {subTab === "stamps" ? (
        <div className="table-wrap" style={{ marginTop: 14 }}>
          <CardTitle
            title="مكتبة الأختام الرسمية (ECDSA + الشعار المعتمد)"
            subtitle="تُرفع الأختام من قبل مدير تقنية المعلومات وتُربط بالمخوّلين بالتوقيع في الجهة"
          />
          {data.stamps.length === 0 ? (
            <Empty label="لا توجد أختام رسمية مسجلة حالياً." />
          ) : (
            <table>
              <thead>
                <tr>
                  <th>المعاينة</th>
                  <th>الرمز</th>
                  <th>المسمى الرسمي</th>
                  <th>الإدارة المرتبطة</th>
                  <th>الحالة</th>
                  <th>الإجراءات</th>
                </tr>
              </thead>
              <tbody>
                {data.stamps.map((s) => (
                  <tr key={s.id}>
                    <td>
                      <AuthImage path={s.imageUrl} alt={s.nameAr} className="stamp-thumb" />
                    </td>
                    <td dir="ltr">
                      <code>{s.code}</code>
                    </td>
                    <td>
                      <strong>{s.nameAr}</strong>
                    </td>
                    <td>{s.departmentNameAr ?? "ختم عام للجهة"}</td>
                    <td>
                      <Badge tone={s.isActive ? "success" : "neutral"}>
                        {s.isActive ? "مفعّل" : "معطّل"}
                      </Badge>
                    </td>
                    <td>
                      <div style={{ display: "flex", gap: 6 }}>
                        <button className="row-action" onClick={() => void toggleStampActive(s)}>
                          {s.isActive ? "تعطيل" : "تفعيل"}
                        </button>
                        <button
                          className="row-action"
                          aria-label={`حذف ${s.nameAr}`}
                          onClick={() => void deleteStamp(s)}
                        >
                          <Trash2 size={14} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      ) : (
        <div className="table-wrap" style={{ marginTop: 14 }}>
          <CardTitle
            title="سجل الشهادات الرقمية للمفوّضين بالتوقيع (ECDSA P-256)"
            subtitle="مراقبة صلاحية الشهادات، إعادة تعيين رمز التوقيع PIN، وسحب أو تجديد المفاتيح"
          />
          {data.signatureProfiles.length === 0 ? (
            <Empty label="لا توجد شهادات توقيع مُصدرة بعد. يمكن تفعيلها من شاشة إدارة المستخدمين." />
          ) : (
            <table>
              <thead>
                <tr>
                  <th>الموظف / الحساب</th>
                  <th>الرقم التسلسلي</th>
                  <th>المسمى والختم</th>
                  <th>المستوى</th>
                  <th>الحالة</th>
                  <th>الإجراءات</th>
                </tr>
              </thead>
              <tbody>
                {data.signatureProfiles.map((p) => {
                  const meta = CERT_STATUS_META[p.certificateStatus] ?? CERT_STATUS_META[0];
                  return (
                    <tr key={p.userId}>
                      <td>
                        <strong>{p.fullNameAr}</strong>
                        <div>
                          <small>
                            {p.username} · {p.departmentNameAr}
                          </small>
                        </div>
                      </td>
                      <td dir="ltr">
                        <code>{p.certificateSerial ?? "—"}</code>
                      </td>
                      <td>
                        <div>{p.printedTitleAr || "—"}</div>
                        <small>
                          {p.officialStampNameAr ?? "بدون ختم"} ·{" "}
                          {p.hasVisualSignature ? "توقيع مرئي مرفق" : "بدون صورة توقيع"}
                        </small>
                      </td>
                      <td>
                        <Badge tone="neutral">المستوى {p.signingAuthorityLevel}</Badge>
                      </td>
                      <td>
                        {p.certificateStatus === 1 && p.mustChangeSigningPin ? (
                          <Badge tone="warning">بانتظار تغيير PIN الأولي</Badge>
                        ) : (
                          <Badge tone={meta.tone}>{meta.label}</Badge>
                        )}
                      </td>
                      <td>
                        <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
                          <button
                            className="row-action"
                            onClick={() => {
                              setPinTarget(p);
                              setNewTempPin("");
                            }}
                          >
                            <KeyRound size={13} /> تعيين PIN
                          </button>
                          <button className="row-action" onClick={() => void renewCertificate(p)}>
                            <RefreshCw size={13} /> تجديد
                          </button>
                          {p.certificateStatus !== 4 && (
                            <button
                              className="row-action"
                              onClick={() => {
                                setRevokeTarget(p);
                                setRevokeReason("");
                              }}
                            >
                              <ShieldAlert size={13} /> سحب
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          )}
        </div>
      )}

      {showStampModal && (
        <Modal title="رفع واعتماد ختم رسمي جديد" onClose={() => setShowStampModal(false)}>
          <form onSubmit={submitNewStamp}>
            <Field label="الرمز البرمجي للختم *">
              <input
                required
                dir="ltr"
                value={stampCode}
                onChange={(e) => setStampCode(e.target.value)}
              />
            </Field>
            <Field label="المسمى الرسمي للختم *">
              <input
                required
                placeholder="مثال: ختم مدير عام الشؤون الإدارية"
                value={stampNameAr}
                onChange={(e) => setStampNameAr(e.target.value)}
              />
            </Field>
            <Field label="الإدارة المرتبطة (اختياري)">
              <select value={stampDeptId} onChange={(e) => setStampDeptId(e.target.value)}>
                <option value="">ختم عام للجهة</option>
                {data.departments.map((d) => (
                  <option key={d.id} value={d.rawId ?? ""}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="ملف صورة الختم (PNG مفضل) *">
              <input
                required
                type="file"
                accept="image/png,image/jpeg,image/webp"
                onChange={(e) => setStampFile(e.target.files?.[0] ?? null)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setShowStampModal(false)}>
                إلغاء
              </Button>
              <Button type="submit">
                <Upload size={14} /> رفع واعتماد الختم
              </Button>
            </div>
          </form>
        </Modal>
      )}

      {pinTarget && (
        <Modal
          title={`إعادة تعيين PIN التوقيع — ${pinTarget.username}`}
          onClose={() => setPinTarget(null)}
        >
          <form onSubmit={submitPinReset}>
            <Field label="رمز التوقيع المؤقت الجديد (6 إلى 12 خانة) *">
              <input
                required
                type="password"
                minLength={6}
                maxLength={12}
                dir="ltr"
                placeholder="مثال: 654321"
                value={newTempPin}
                onChange={(e) => setNewTempPin(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setPinTarget(null)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ PIN وفك القفل</Button>
            </div>
          </form>
        </Modal>
      )}

      {revokeTarget && (
        <Modal
          title={`سحب الشهادة الرقمية — ${revokeTarget.username}`}
          onClose={() => setRevokeTarget(null)}
        >
          <form onSubmit={submitRevoke}>
            <Field label="سبب سحب الشهادة *">
              <input
                required
                placeholder="مثال: نقل الموظف / اشتباه اختراق"
                value={revokeReason}
                onChange={(e) => setRevokeReason(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setRevokeTarget(null)}>
                إلغاء
              </Button>
              <Button type="submit">سحب الشهادة نهائياً</Button>
            </div>
          </form>
        </Modal>
      )}

      {renewTarget && (
        <Modal
          title={`تجديد الشهادة الرقمية — ${renewTarget.username}`}
          onClose={() => setRenewTarget(null)}
        >
          <form onSubmit={submitRenewCertificate}>
            <Field label="رمز PIN مؤقت جديد للتجديد (6 إلى 12 خانة) *">
              <input
                required
                type="password"
                minLength={6}
                maxLength={12}
                dir="ltr"
                placeholder="أدخل رمزاً مؤقتاً يُبلّغ به الموظف"
                value={renewTempPin}
                onChange={(e) => setRenewTempPin(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setRenewTarget(null)}>
                إلغاء
              </Button>
              <Button type="submit">تجديد الشهادة</Button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
}
