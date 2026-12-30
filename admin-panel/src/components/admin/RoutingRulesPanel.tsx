import { useCallback, useEffect, useState } from "react";
import { AlertTriangle, Plus, Trash2, CheckCircle2, Eye, GitBranch } from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { Badge, Button, Card, CardTitle, Field, Modal } from "./ui";

interface RoutingRuleRow {
  id: string;
  fromDepartmentId: string | null;
  fromRoleCode: string | null;
  toDepartmentId: string | null;
  toRoleCode: string | null;
  allowExclusive: boolean;
  allowSharedNeedsReply: boolean;
  allowSharedForInfo: boolean;
  allowInternalAssignment: boolean;
  isAllowed: boolean;
  isActive: boolean;
  notesAr: string | null;
}

interface TrackingRuleRow {
  id: string;
  departmentId: string | null;
  roleCode: string | null;
  userId: string | null;
  canViewAllTimelines: boolean;
  canAssignInternally: boolean;
  isActive: boolean;
  notesAr: string | null;
}

interface DeptManagerStatus {
  departmentId: string;
  code: string;
  nameAr: string;
  managerEmployeeId: string | null;
  managerNameAr: string | null;
  hasActiveManager: boolean;
}

interface OverviewResponse {
  routingRules: RoutingRuleRow[];
  trackingRules: TrackingRuleRow[];
  departments: DeptManagerStatus[];
}

export function RoutingRulesPanel() {
  const { data, executeApi } = useAdmin();
  const [overview, setOverview] = useState<OverviewResponse | null>(null);
  const [ruleModal, setRuleModal] = useState(false);
  const [trackModal, setTrackModal] = useState(false);

  const [ruleForm, setRuleForm] = useState({
    fromDepartmentId: "",
    fromRoleCode: "",
    toDepartmentId: "",
    toRoleCode: "",
    isAllowed: true,
    allowExclusive: true,
    allowSharedNeedsReply: true,
    allowSharedForInfo: true,
    allowInternalAssignment: true,
    notesAr: "",
  });

  const [trackForm, setTrackForm] = useState({
    departmentId: "",
    roleCode: "",
    userId: "",
    canViewAllTimelines: true,
    canAssignInternally: true,
    notesAr: "",
  });

  const loadOverview = useCallback(async () => {
    try {
      const res = await apiFetch<OverviewResponse>("/api/admin/routing-rules/overview");
      setOverview(res);
    } catch {
      // Keep UI quiet when endpoint is temporarily unavailable
    }
  }, []);

  useEffect(() => {
    void loadOverview();
  }, [loadOverview]);

  const deptName = (id: string | null) =>
    id
      ? (overview?.departments.find((d) => d.departmentId === id)?.nameAr ?? "إدارة محددة")
      : "جميع الإدارات";

  const roleName = (code: string | null) =>
    code ? (data.roleTemplates.find((r) => r.roleCode === code)?.nameAr ?? code) : "جميع الأدوار";

  const userName = (id: string | null) => {
    if (!id) return "—";
    const u = data.users.find((x) => x.rawId === id);
    if (!u) return "مستخدم محدد";
    return data.employees.find((e) => e.id === u.employeeId)?.name ?? u.username;
  };

  const missingManagers = overview?.departments.filter((d) => !d.hasActiveManager) ?? [];

  return (
    <div style={{ marginTop: 18, display: "grid", gap: 16 }}>
      {missingManagers.length > 0 && (
        <Card>
          <div className="alert danger" style={{ margin: 0 }}>
            <AlertTriangle size={18} />
            <span>
              <strong>تنبيه تعيين المدراء:</strong> توجد <strong>{missingManagers.length}</strong>{" "}
              إدارة بدون مدير نشط ({missingManagers.map((d) => d.nameAr).join("، ")}). عند الإحالة
              إلى إدارة بدون مدير دون تحديد موظف، سيمنع الخادم الإحالة حتى يُعيَّن مدير من صفحة «الهيكل
              الإداري».
            </span>
          </div>
        </Card>
      )}

      <Card>
        <CardTitle
          title="قواعد الإحالة (من يحيل لمن)"
          subtitle="الوضع الافتراضي: الإحالة مسموحة للجميع. أضف قاعدة لتقييد أو تخصيص الإحالة غير المشتركة أو المشتركة."
        >
          <Button
            onClick={() => {
              setRuleForm({
                fromDepartmentId: "",
                fromRoleCode: "",
                toDepartmentId: "",
                toRoleCode: "",
                isAllowed: true,
                allowExclusive: true,
                allowSharedNeedsReply: true,
                allowSharedForInfo: true,
                allowInternalAssignment: true,
                notesAr: "",
              });
              setRuleModal(true);
            }}
          >
            <Plus size={14} /> إضافة قاعدة إحالة
          </Button>
        </CardTitle>

        {(overview?.routingRules.length ?? 0) === 0 ? (
          <div className="alert" style={{ marginTop: 8 }}>
            <CheckCircle2 size={16} />
            <span>لا توجد قيود مضافة حالياً — الإحالة مسموحة لجميع الإدارات والأدوار افتراضياً.</span>
          </div>
        ) : (
          <div className="table-wrap" style={{ marginTop: 10 }}>
            <table>
              <thead>
                <tr>
                  <th>من جهة / دور</th>
                  <th>إلى جهة / دور</th>
                  <th>الحكم</th>
                  <th>الأنواع المشمولة</th>
                  <th>ملاحظة</th>
                  <th>إجراء</th>
                </tr>
              </thead>
              <tbody>
                {overview!.routingRules.map((r) => {
                  const modes = [
                    r.allowExclusive && "غير مشتركة",
                    r.allowSharedNeedsReply && "مشتركة تحتاج رداً",
                    r.allowSharedForInfo && "مشتركة للاطلاع",
                    r.allowInternalAssignment && "تكليف داخلي",
                  ]
                    .filter(Boolean)
                    .join("، ");
                  return (
                    <tr key={r.id}>
                      <td>
                        {deptName(r.fromDepartmentId)} · {roleName(r.fromRoleCode)}
                      </td>
                      <td>
                        {deptName(r.toDepartmentId)} · {roleName(r.toRoleCode)}
                      </td>
                      <td>
                        <Badge tone={r.isAllowed ? "success" : "danger"}>
                          {r.isAllowed ? "مسموح" : "ممنوع"}
                        </Badge>
                      </td>
                      <td>{modes || "—"}</td>
                      <td>{r.notesAr || "—"}</td>
                      <td>
                        <button
                          type="button"
                          className="row-action"
                          aria-label="حذف قاعدة الإحالة"
                          onClick={() =>
                            void executeApi(
                              () =>
                                apiFetch(`/api/admin/routing-rules/rules/${r.id}`, {
                                  method: "DELETE",
                                }),
                              "حذف قاعدة الإحالة",
                            ).then(() => loadOverview())
                          }
                        >
                          <Trash2 size={13} />
                        </button>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <Card>
        <CardTitle
          title="حق متابعة سير المعاملة والتكليف الداخلي"
          subtitle="يرى سير المعاملة تلقائياً من أحالها والإدارات العليا والمدراء العامون ضمن السرية. أضف هنا من له حق متابعة إضافي أو صلاحية تكليف موظف داخل إدارته."
        >
          <Button
            onClick={() => {
              setTrackForm({
                departmentId: "",
                roleCode: "",
                userId: "",
                canViewAllTimelines: true,
                canAssignInternally: true,
                notesAr: "",
              });
              setTrackModal(true);
            }}
          >
            <Eye size={14} /> إضافة قاعدة متابعة / تكليف
          </Button>
        </CardTitle>

        {(overview?.trackingRules.length ?? 0) === 0 ? (
          <div className="alert" style={{ marginTop: 8 }}>
            <GitBranch size={16} />
            <span>
              المتابعة الواسعة مفعّلة افتراضياً للإدارات العليا والمدراء العامين، والتكليف الداخلي
              مفعّل تلقائياً لمديري الإدارات.
            </span>
          </div>
        ) : (
          <div className="table-wrap" style={{ marginTop: 10 }}>
            <table>
              <thead>
                <tr>
                  <th>الإدارة</th>
                  <th>الدور</th>
                  <th>المستخدم</th>
                  <th>متابعة سير المعاملات</th>
                  <th>تكليف موظف داخلي</th>
                  <th>ملاحظة</th>
                  <th>إجراء</th>
                </tr>
              </thead>
              <tbody>
                {overview!.trackingRules.map((t) => (
                  <tr key={t.id}>
                    <td>{t.departmentId ? deptName(t.departmentId) : "—"}</td>
                    <td>{t.roleCode ? roleName(t.roleCode) : "—"}</td>
                    <td>{userName(t.userId)}</td>
                    <td>
                      <Badge tone={t.canViewAllTimelines ? "success" : "neutral"}>
                        {t.canViewAllTimelines ? "مسموح" : "غير مسموح"}
                      </Badge>
                    </td>
                    <td>
                      <Badge tone={t.canAssignInternally ? "success" : "neutral"}>
                        {t.canAssignInternally ? "مسموح" : "غير مسموح"}
                      </Badge>
                    </td>
                    <td>{t.notesAr || "—"}</td>
                    <td>
                      <button
                        type="button"
                        className="row-action"
                        aria-label="حذف قاعدة المتابعة"
                        onClick={() =>
                          void executeApi(
                            () =>
                              apiFetch(`/api/admin/routing-rules/tracking/${t.id}`, {
                                method: "DELETE",
                              }),
                            "حذف قاعدة المتابعة",
                          ).then(() => loadOverview())
                        }
                      >
                        <Trash2 size={13} />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {ruleModal && (
        <Modal wide title="إضافة قاعدة إحالة جديدة" onClose={() => setRuleModal(false)}>
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch("/api/admin/routing-rules/rules", {
                    method: "POST",
                    body: JSON.stringify({
                      fromDepartmentId: ruleForm.fromDepartmentId || null,
                      fromRoleCode: ruleForm.fromRoleCode || null,
                      toDepartmentId: ruleForm.toDepartmentId || null,
                      toRoleCode: ruleForm.toRoleCode || null,
                      isAllowed: ruleForm.isAllowed,
                      allowExclusive: ruleForm.allowExclusive,
                      allowSharedNeedsReply: ruleForm.allowSharedNeedsReply,
                      allowSharedForInfo: ruleForm.allowSharedForInfo,
                      allowInternalAssignment: ruleForm.allowInternalAssignment,
                      notesAr: ruleForm.notesAr.trim() || null,
                    }),
                  }),
                "حفظ قاعدة الإحالة",
              ).then((ok) => {
                if (ok) {
                  setRuleModal(false);
                  void loadOverview();
                }
              });
            }}
          >
            <div className="form-grid">
              <Field label="الإدارة المُحيلة (اختياري)">
                <select
                  value={ruleForm.fromDepartmentId}
                  onChange={(e) => setRuleForm({ ...ruleForm, fromDepartmentId: e.target.value })}
                >
                  <option value="">جميع الإدارات</option>
                  {overview?.departments.map((d) => (
                    <option key={d.departmentId} value={d.departmentId}>
                      {d.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="دور المُحيل (اختياري)">
                <select
                  value={ruleForm.fromRoleCode}
                  onChange={(e) => setRuleForm({ ...ruleForm, fromRoleCode: e.target.value })}
                >
                  <option value="">جميع الأدوار</option>
                  {data.roleTemplates.map((r) => (
                    <option key={r.id} value={r.roleCode}>
                      {r.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="الإدارة المستلمة (اختياري)">
                <select
                  value={ruleForm.toDepartmentId}
                  onChange={(e) => setRuleForm({ ...ruleForm, toDepartmentId: e.target.value })}
                >
                  <option value="">جميع الإدارات</option>
                  {overview?.departments.map((d) => (
                    <option key={d.departmentId} value={d.departmentId}>
                      {d.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="دور المستلم (اختياري)">
                <select
                  value={ruleForm.toRoleCode}
                  onChange={(e) => setRuleForm({ ...ruleForm, toRoleCode: e.target.value })}
                >
                  <option value="">جميع الأدوار</option>
                  {data.roleTemplates.map((r) => (
                    <option key={r.id} value={r.roleCode}>
                      {r.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
            </div>

            <div className="form-grid" style={{ marginTop: 8 }}>
              <Field label="نوع القاعدة">
                <select
                  value={ruleForm.isAllowed ? "allow" : "deny"}
                  onChange={(e) =>
                    setRuleForm({ ...ruleForm, isAllowed: e.target.value === "allow" })
                  }
                >
                  <option value="allow">سماح بالإحالة</option>
                  <option value="deny">منع الإحالة</option>
                </select>
              </Field>
              <Field label="ملاحظة توضيحية (اختياري)">
                <input
                  value={ruleForm.notesAr}
                  placeholder="مثال: يحال فقط عبر مدير الإدارة"
                  onChange={(e) => setRuleForm({ ...ruleForm, notesAr: e.target.value })}
                />
              </Field>
            </div>

            <div style={{ display: "flex", flexWrap: "wrap", gap: 16, margin: "12px 0" }}>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={ruleForm.allowExclusive}
                  onChange={(e) => setRuleForm({ ...ruleForm, allowExclusive: e.target.checked })}
                />
                إحالة غير مشتركة
              </label>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={ruleForm.allowSharedNeedsReply}
                  onChange={(e) =>
                    setRuleForm({ ...ruleForm, allowSharedNeedsReply: e.target.checked })
                  }
                />
                مشتركة تحتاج رداً
              </label>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={ruleForm.allowSharedForInfo}
                  onChange={(e) =>
                    setRuleForm({ ...ruleForm, allowSharedForInfo: e.target.checked })
                  }
                />
                مشتركة للاطلاع
              </label>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={ruleForm.allowInternalAssignment}
                  onChange={(e) =>
                    setRuleForm({ ...ruleForm, allowInternalAssignment: e.target.checked })
                  }
                />
                تكليف داخلي
              </label>
            </div>

            <div className="modal-actions">
              <Button secondary onClick={() => setRuleModal(false)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ القاعدة</Button>
            </div>
          </form>
        </Modal>
      )}

      {trackModal && (
        <Modal wide title="إضافة صلاحية متابعة / تكليف داخلي" onClose={() => setTrackModal(false)}>
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch("/api/admin/routing-rules/tracking", {
                    method: "POST",
                    body: JSON.stringify({
                      departmentId: trackForm.departmentId || null,
                      roleCode: trackForm.roleCode || null,
                      userId: trackForm.userId || null,
                      canViewAllTimelines: trackForm.canViewAllTimelines,
                      canAssignInternally: trackForm.canAssignInternally,
                      notesAr: trackForm.notesAr.trim() || null,
                    }),
                  }),
                "حفظ قاعدة المتابعة",
              ).then((ok) => {
                if (ok) {
                  setTrackModal(false);
                  void loadOverview();
                }
              });
            }}
          >
            <div className="form-grid">
              <Field label="الإدارة (اختر واحداً على الأقل)">
                <select
                  value={trackForm.departmentId}
                  onChange={(e) => setTrackForm({ ...trackForm, departmentId: e.target.value })}
                >
                  <option value="">غير محدد</option>
                  {overview?.departments.map((d) => (
                    <option key={d.departmentId} value={d.departmentId}>
                      {d.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="الدور الوظيفي">
                <select
                  value={trackForm.roleCode}
                  onChange={(e) => setTrackForm({ ...trackForm, roleCode: e.target.value })}
                >
                  <option value="">غير محدد</option>
                  {data.roleTemplates.map((r) => (
                    <option key={r.id} value={r.roleCode}>
                      {r.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="مستخدم محدد">
                <select
                  value={trackForm.userId}
                  onChange={(e) => setTrackForm({ ...trackForm, userId: e.target.value })}
                >
                  <option value="">غير محدد</option>
                  {data.users
                    .filter((u) => u.rawId)
                    .map((u) => (
                      <option key={u.id} value={u.rawId!}>
                        {data.employees.find((emp) => emp.id === u.employeeId)?.name ?? u.username}
                      </option>
                    ))}
                </select>
              </Field>
              <Field label="ملاحظة (اختياري)">
                <input
                  value={trackForm.notesAr}
                  placeholder="مثال: مكتب المتابعة والتفتيش"
                  onChange={(e) => setTrackForm({ ...trackForm, notesAr: e.target.value })}
                />
              </Field>
            </div>

            <div style={{ display: "flex", flexWrap: "wrap", gap: 16, margin: "12px 0" }}>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={trackForm.canViewAllTimelines}
                  onChange={(e) =>
                    setTrackForm({ ...trackForm, canViewAllTimelines: e.target.checked })
                  }
                />
                حق متابعة سير المعاملات (ضمن السرية)
              </label>
              <label style={{ display: "flex", gap: 6, alignItems: "center" }}>
                <input
                  type="checkbox"
                  checked={trackForm.canAssignInternally}
                  onChange={(e) =>
                    setTrackForm({ ...trackForm, canAssignInternally: e.target.checked })
                  }
                />
                صلاحية تكليف موظف داخل إدارته
              </label>
            </div>

            <div className="modal-actions">
              <Button secondary onClick={() => setTrackModal(false)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ القاعدة</Button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
}
