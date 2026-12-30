import { useState } from "react";
import {
  Plus,
  Download,
  UsersRound,
  ShieldCheck,
  Monitor,
  KeyRound,
  Snowflake,
  Trash2,
  Pencil,
  ArrowUpLeft,
  LockKeyhole,
  CircleCheck,
  Award,
  RefreshCw,
  ShieldAlert,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { canChangeAdmin, type User } from "../../lib/governance";

const CERT_LABELS: Record<
  number,
  { text: string; tone: "success" | "warning" | "danger" | "neutral" }
> = {
  0: { text: "قيد التهيئة", tone: "neutral" },
  1: { text: "شهادة نشطة", tone: "success" },
  2: { text: "PIN مقفل", tone: "danger" },
  3: { text: "شهادة معلقة", tone: "warning" },
  4: { text: "شهادة مسحوبة", tone: "danger" },
};
import {
  Button,
  Card,
  Badge,
  PageHead,
  FilterBar,
  Pagination,
  Modal,
  Field,
  useFilters,
  Empty,
  downloadCsv,
  DualDate,
} from "./ui";

export function Users() {
  const { data, executeApi, notify } = useAdmin();
  const { q, filter, page } = useFilters();
  const [view, setView] = useState<User | null>(null);
  const [edit, setEdit] = useState<User | null | false>(false);
  const [warning, setWarning] = useState("");
  const [sigFile, setSigFile] = useState<File | null>(null);
  const [sigPinModalUser, setSigPinModalUser] = useState<User | null>(null);
  const [sigPinInput, setSigPinInput] = useState("");
  const [sigRevokeUser, setSigRevokeUser] = useState<User | null>(null);
  const [sigRevokeReason, setSigRevokeReason] = useState("");
  const [sigRenewModalUser, setSigRenewModalUser] = useState<User | null>(null);
  const [sigRenewPinInput, setSigRenewPinInput] = useState("");
  const [resetPwdModalUser, setResetPwdModalUser] = useState<User | null>(null);
  const [resetPwdInput, setResetPwdInput] = useState("");
  const [form, setForm] = useState({
    existingEmployeeRawId: "",
    username: "",
    fullNameAr: "",
    employeeNumber: "",
    departmentRawId: "",
    sectionRawId: "",
    jobTitleAr: "موظف مراسلات",
    role: "موظف قيد",
    roleTemplateId: "",
    rlsLevel: 2,
    clearanceLevel: 2,
    excludeFromInboxes: false,
    status: "نشط",
    password: "",
    isSigningEnabled: false,
    signingAuthorityLevel: 1,
    printedTitleAr: "",
    officialStampId: "",
    temporarySigningPin: "",
    mustChangeSigningPin: true,
  });

  const employee = (u: User) => data.employees.find((e) => e.id === u.employeeId);
  const section = (u: User) => data.sections.find((s) => s.id === employee(u)?.sectionId);
  const department = (u: User) =>
    data.departments.find(
      (d) => d.rawId === employee(u)?.departmentRawId || d.id === section(u)?.departmentId,
    );
  const sessions = (u: User) => data.sessions.filter((s) => s.userId === u.id && s.active);
  const unlinkedEmployees = data.employees.filter(
    (e) => !e.archived && !e.hasUserAccount && !data.users.some((u) => u.employeeRawId === e.rawId),
  );

  const filtered = data.users.filter(
    (u) =>
      `${u.username} ${employee(u)?.name ?? ""} ${department(u)?.name ?? ""}`.includes(q) &&
      (!filter || u.status === filter),
  );
  const shown = filtered.slice(
    (Math.min(page, Math.max(1, Math.ceil(filtered.length / 7))) - 1) * 7,
    Math.min(page, Math.max(1, Math.ceil(filtered.length / 7))) * 7,
  );

  const open = (u: User | null) => {
    setEdit(u);
    setSigFile(null);
    if (u) {
      const emp = employee(u);
      const tpl =
        data.roleTemplates.find((r) => r.id === u.roleRawId || r.nameAr === u.role) ??
        data.roleTemplates[0];
      setForm({
        existingEmployeeRawId: emp?.rawId ?? "",
        username: u.username,
        fullNameAr: emp?.name ?? u.username,
        employeeNumber: emp?.employeeNumber ?? "EMP",
        departmentRawId: emp?.departmentRawId ?? data.departments[0]?.rawId ?? "",
        sectionRawId: emp?.sectionRawId ?? "",
        jobTitleAr: emp?.jobTitleAr ?? "موظف",
        role: tpl?.nameAr ?? u.role,
        roleTemplateId: tpl?.id ?? u.roleRawId ?? "",
        rlsLevel: u.rlsLevel ?? 2,
        clearanceLevel: u.clearanceLevel ?? 1,
        excludeFromInboxes: Boolean(u.excludeFromInboxes),
        status: u.status,
        password: "",
        isSigningEnabled: Boolean(u.isSigningEnabled),
        signingAuthorityLevel:
          u.signingAuthorityLevel && u.signingAuthorityLevel > 0 ? u.signingAuthorityLevel : 1,
        printedTitleAr: u.printedTitleAr ?? emp?.jobTitleAr ?? "",
        officialStampId: u.officialStampId ?? "",
        temporarySigningPin: "",
        mustChangeSigningPin: u.mustChangeSigningPin ?? true,
      });
    } else {
      const defaultDept = data.departments[0]?.rawId ?? "";
      const defaultSec = data.sections.find((s) => s.departmentRawId === defaultDept)?.rawId ?? "";
      const defaultTpl =
        data.roleTemplates.find((r) => r.roleCode !== "ItSystemAdmin") ?? data.roleTemplates[0];
      setForm({
        existingEmployeeRawId: "",
        username: "",
        fullNameAr: "",
        employeeNumber: `EMP-${Date.now().toString().slice(-4)}`,
        departmentRawId: defaultDept,
        sectionRawId: defaultSec,
        jobTitleAr: "موظف إداري",
        role: defaultTpl?.nameAr ?? "موظف قيد",
        roleTemplateId: defaultTpl?.id ?? "",
        rlsLevel: defaultTpl?.defaultRlsScopeLevel ?? 2,
        clearanceLevel: defaultTpl?.defaultMaxClearance ?? 2,
        excludeFromInboxes: Boolean(
          defaultTpl?.roleCode === "ItSystemAdmin" || defaultTpl?.roleCode === "AuditReviewer",
        ),
        status: "نشط",
        password: "",
        isSigningEnabled: false,
        signingAuthorityLevel: 1,
        printedTitleAr: "موظف إداري",
        officialStampId: "",
        temporarySigningPin: "",
        mustChangeSigningPin: true,
      });
    }
  };

  const guard = (u: User, status: string, role: string) => {
    if (!canChangeAdmin(data.users, u.id, status, role)) {
      setWarning(
        "حماية آخر مسؤول نظام نشط (BR-09): لا يمكن تجميد أو حذف أو إزالة دور آخر مسؤول نظام لتجنب فقدان الوصول المؤسسي.",
      );
      return false;
    }
    return true;
  };

  const save = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!form.username.trim()) return;
    const targetTpl =
      data.roleTemplates.find((r) => r.id === form.roleTemplateId || r.nameAr === form.role) ??
      data.roleTemplates[0];
    if (!targetTpl) {
      notify("تعذر العثور على معرف قالب الدور في الخادم");
      return;
    }

    const configureSigningIfNeeded = async (userId: string) => {
      const fd = new FormData();
      fd.append("isSigningEnabled", String(form.isSigningEnabled));
      fd.append("signingAuthorityLevel", String(form.signingAuthorityLevel));
      fd.append("printedTitleAr", form.printedTitleAr.trim() || form.jobTitleAr.trim());
      if (form.officialStampId) fd.append("officialStampId", form.officialStampId);
      if (form.temporarySigningPin.trim()) {
        fd.append("temporarySigningPin", form.temporarySigningPin.trim());
      }
      fd.append("mustChangeSigningPin", String(form.mustChangeSigningPin));
      if (sigFile) fd.append("visualSignatureFile", sigFile);

      await apiFetch(`/api/admin/signatures/users/${userId}/configure`, {
        method: "POST",
        body: fd,
      });
    };

    if (edit) {
      if (!guard(edit, form.status, targetTpl.nameAr)) return;
      const ok = await executeApi(async () => {
        await apiFetch(`/api/admin/users/${edit.rawId}`, {
          method: "PUT",
          body: JSON.stringify({
            roleTemplateId: targetTpl.id,
            rlsScopeLevel: form.rlsLevel,
            maxClearanceLevel: form.clearanceLevel,
            isAdminAppAllowed: Boolean(targetTpl.isAdminAppRole),
            isActive: form.status === "نشط",
            excludeFromInboxes: form.excludeFromInboxes,
          }),
        });
        if (edit.rawId && (form.isSigningEnabled || edit.isSigningEnabled)) {
          await configureSigningIfNeeded(edit.rawId);
        }
      }, "تحديث حساب المستخدم وإعدادات التوقيع");
      if (ok) setEdit(false);
    } else {
      if (form.password.trim().length === 0 || form.password.length < 6) {
        notify("يجب أن لا تقل كلمة المرور عن 6 خانات.");
        return;
      }
      const linkedEmp = form.existingEmployeeRawId
        ? data.employees.find((emp) => emp.rawId === form.existingEmployeeRawId)
        : undefined;
      const ok = await executeApi(async () => {
        const created = await apiFetch<{ id: string }>("/api/admin/users", {
          method: "POST",
          body: JSON.stringify({
            employeeNumber: linkedEmp?.employeeNumber ?? form.employeeNumber.trim(),
            fullNameAr: linkedEmp?.name ?? (form.fullNameAr.trim() || form.username.trim()),
            jobTitleAr: linkedEmp?.jobTitleAr ?? form.jobTitleAr,
            departmentId: linkedEmp?.departmentRawId ?? form.departmentRawId,
            sectionId: (linkedEmp ? linkedEmp.sectionRawId : form.sectionRawId) || null,
            username: form.username.trim(),
            initialPassword: form.password,
            roleTemplateId: targetTpl.id,
            rlsScopeLevel: form.rlsLevel,
            maxClearanceLevel: form.clearanceLevel,
            isAdminAppAllowed: Boolean(targetTpl.isAdminAppRole),
            excludeFromInboxes: form.excludeFromInboxes,
            allowedHijriYears: data.years
              .filter((y) => y.detail === "نشطة")
              .map((y) => Number(y.name)),
            existingEmployeeId: linkedEmp?.rawId ?? null,
            isSigningEnabled: form.isSigningEnabled,
            signingAuthorityLevel: form.signingAuthorityLevel,
            printedTitleAr: form.printedTitleAr.trim() || form.jobTitleAr.trim(),
            officialStampId: form.officialStampId || null,
            temporarySigningPin: form.temporarySigningPin.trim() || null,
            mustChangeSigningPin: form.mustChangeSigningPin,
          }),
        });
        if (created?.id && form.isSigningEnabled && sigFile) {
          await configureSigningIfNeeded(created.id);
        }
      }, "إنشاء حساب مستخدم مستقل");
      if (ok) setEdit(false);
    }
  };

  const toggleActive = async (u: User, targetActive: boolean) => {
    if (!guard(u, targetActive ? "نشط" : "مجمّد", u.role)) return;
    if (targetActive && u.status === "مقفل مؤقتًا") {
      await executeApi(
        () => apiFetch(`/api/admin/users/${u.rawId}/unlock`, { method: "POST" }),
        "إلغاء قفل الحساب",
      );
    } else {
      await executeApi(
        () =>
          apiFetch(`/api/admin/users/${u.rawId}`, {
            method: "PUT",
            body: JSON.stringify({
              roleTemplateId: u.roleRawId,
              rlsScopeLevel: u.rlsLevel ?? 2,
              maxClearanceLevel: u.clearanceLevel ?? 1,
              isAdminAppAllowed: Boolean(u.isAdminAppAllowed),
              isActive: targetActive,
              excludeFromInboxes: Boolean(u.excludeFromInboxes),
            }),
          }),
        targetActive ? "تفعيل الحساب" : "تجميد حساب المستخدم",
      );
    }
    setView(null);
  };

  return (
    <>
      <PageHead
        eyebrow="إدارة الهوية والجلسات · SCR-25"
        title="المستخدمون والجلسات"
        description="إدارة حسابات المستخدمين المربوطة بقاعدة SQL Server وإبطال الجلسات الفوري عبر SignalR."
      >
        <Button
          secondary
          onClick={() =>
            downloadCsv(
              filtered.map((u) => ({
                المستخدم: u.username,
                الرمز_الجنائي: u.forensicTraceCode || "—",
                الموظف: employee(u)?.name,
                الإدارة: department(u)?.name,
                الدور: u.role,
                الحالة: u.status,
              })),
              "tarassul-users.csv",
            )
          }
        >
          <Download size={14} /> تصدير CSV
        </Button>
        <Button onClick={() => open(null)}>
          <Plus size={15} /> إضافة مستخدم
        </Button>
      </PageHead>

      <div className="summary-grid">
        <Card className="summary-card">
          <div>
            <p>إجمالي المستخدمين</p>
            <strong>{data.users.length}</strong>
          </div>
          <UsersRound size={28} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>حسابات نشطة</p>
            <strong>{data.users.filter((u) => u.status === "نشط").length}</strong>
          </div>
          <ShieldCheck size={28} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>جلسات الاتصال الحالية</p>
            <strong>{data.sessions.filter((s) => s.active).length}</strong>
          </div>
          <Monitor size={28} />
        </Card>
      </div>

      <Card>
        <FilterBar
          placeholder="ابحث باسم المستخدم أو الموظف أو الإدارة..."
          options={["نشط", "مقفل مؤقتًا", "مجمّد"]}
        />
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>المستخدم / الموظف المرتبط</th>
                <th>الرمز الجنائي (DLP)</th>
                <th>الإدارة / القسم</th>
                <th>قالب الدور</th>
                <th>التوقيع الرقمي (PKI)</th>
                <th>الحالة</th>
                <th>الجلسات</th>
                <th>آخر دخول</th>
                <th>الإجراءات</th>
              </tr>
            </thead>
            <tbody>
              {shown.map((u) => (
                <tr key={u.id}>
                  <td>
                    <div className="user-cell">
                      <div className="avatar">{(employee(u)?.name ?? u.username).slice(0, 2)}</div>
                      <div>
                        <strong>{employee(u)?.name ?? u.username}</strong>
                        <small dir="ltr">{u.username}</small>
                      </div>
                    </div>
                  </td>
                  <td>
                    <code
                      dir="ltr"
                      style={{
                        background: "var(--forest-tint, #edf5f3)",
                        color: "var(--primary, #114b43)",
                        padding: "3px 8px",
                        borderRadius: 6,
                        fontWeight: 700,
                      }}
                    >
                      {u.forensicTraceCode || "—"}
                    </code>
                  </td>
                  <td>
                    <strong>{department(u)?.name ?? "—"}</strong>
                    <small>{section(u)?.name ?? "—"}</small>
                  </td>
                  <td>
                    <Badge tone={u.role === "مسؤول نظام IT" ? "warning" : "neutral"}>
                      {u.role}
                    </Badge>
                  </td>
                  <td>
                    {u.isSigningEnabled ? (
                      <div>
                        {u.certificateStatus === 1 && u.mustChangeSigningPin ? (
                          <Badge tone="warning">بانتظار تغيير PIN</Badge>
                        ) : (
                          <Badge
                            tone={(CERT_LABELS[u.certificateStatus ?? 0] ?? CERT_LABELS[0]).tone}
                          >
                            {(CERT_LABELS[u.certificateStatus ?? 0] ?? CERT_LABELS[0]).text}
                          </Badge>
                        )}
                        <div>
                          <small dir="ltr">{u.certificateSerial ?? "—"}</small>
                        </div>
                      </div>
                    ) : (
                      <small>غير مفوّض</small>
                    )}
                  </td>
                  <td>
                    <Badge
                      tone={
                        u.status === "نشط" ? "success" : u.status === "مجمّد" ? "danger" : "warning"
                      }
                    >
                      {u.status}
                    </Badge>
                  </td>
                  <td>
                    <span className="session-number">{sessions(u).length}</span>
                  </td>
                  <td>
                    {u.lastLogin === "لم يسجل الدخول" ? (
                      <small>لم يسجل الدخول</small>
                    ) : (
                      <DualDate value={u.lastLogin} />
                    )}
                  </td>
                  <td>
                    <button
                      className="row-action"
                      aria-label={`إدارة ${u.username}`}
                      onClick={() => setView(u)}
                    >
                      إدارة <ArrowUpLeft size={13} />
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {!shown.length && <Empty />}
        <Pagination count={filtered.length} />
      </Card>

      {view && (
        <Modal drawer title={`إدارة حساب ${view.username}`} onClose={() => setView(null)}>
          <div className="user-profile">
            <div className="avatar large">
              {(employee(view)?.name ?? view.username).slice(0, 2)}
            </div>
            <h2>{employee(view)?.name ?? view.username}</h2>
            <p>{[department(view)?.name, section(view)?.name].filter(Boolean).join(" · ")}</p>
            <Badge tone={view.status === "نشط" ? "success" : "warning"}>{view.status}</Badge>
            <div
              style={{
                marginTop: 8,
                display: "flex",
                gap: 8,
                flexWrap: "wrap",
                justifyContent: "center",
              }}
            >
              <Badge tone="neutral">
                <span dir="ltr">DLP: {view.forensicTraceCode || "—"}</span>
              </Badge>
              {view.isSigningEnabled && (
                <Badge tone={(CERT_LABELS[view.certificateStatus ?? 0] ?? CERT_LABELS[0]).tone}>
                  <Award size={12} />{" "}
                  {(CERT_LABELS[view.certificateStatus ?? 0] ?? CERT_LABELS[0]).text}
                </Badge>
              )}
            </div>
            {view.certificateSerial && (
              <small dir="ltr" style={{ marginTop: 4, display: "block" }}>
                PKI: {view.certificateSerial}
              </small>
            )}
          </div>

          {(view.isSigningEnabled || Boolean(view.certificateSerial)) && view.rawId && (
            <div style={{ marginBottom: 18 }}>
              <h3 style={{ marginBottom: 10 }}>التوقيع الإلكتروني والشهادة الرقمية</h3>
              <div className="drawer-action-grid">
                <Button
                  secondary
                  onClick={() => {
                    setSigPinModalUser(view);
                    setSigPinInput("");
                  }}
                >
                  <KeyRound size={14} /> إعادة تعيين PIN وفك القفل
                </Button>
                <Button
                  secondary
                  onClick={() => {
                    setSigRenewModalUser(view);
                    setSigRenewPinInput("");
                  }}
                >
                  <RefreshCw size={14} /> تجديد الشهادة
                </Button>
                {view.certificateStatus !== 4 && (
                  <Button
                    secondary
                    onClick={() => {
                      setSigRevokeUser(view);
                      setSigRevokeReason("");
                    }}
                  >
                    <ShieldAlert size={14} /> إيقاف / سحب الشهادة
                  </Button>
                )}
              </div>
            </div>
          )}

          <div className="drawer-action-grid">
            <Button
              secondary
              onClick={() => {
                open(view);
                setView(null);
              }}
            >
              <Pencil size={14} /> تعديل الحساب
            </Button>
            <Button
              secondary
              onClick={() => {
                setResetPwdModalUser(view);
                setResetPwdInput("");
              }}
            >
              <KeyRound size={14} /> فرض تغيير كلمة المرور
            </Button>
            <Button secondary onClick={() => void toggleActive(view, view.status !== "نشط")}>
              {view.status === "نشط" ? <Snowflake size={14} /> : <LockKeyhole size={14} />}{" "}
              {view.status === "نشط" ? "تجميد الحساب" : "إلغاء القفل / تفعيل"}
            </Button>
            <Button secondary onClick={() => void toggleActive(view, false)}>
              <Trash2 size={14} /> تعطيل الحساب
            </Button>
          </div>

          <h3 style={{ marginBlock: "25px 12px" }}>الجلسات النشطة ({sessions(view).length})</h3>
          <Button
            onClick={() => {
              void executeApi(
                () =>
                  apiFetch(`/api/admin/users/${view.rawId}/revoke-sessions`, {
                    method: "POST",
                  }),
                "إبطال جميع الجلسات فوريًا وإخطار المستخدم",
              );
              setView(null);
            }}
          >
            إبطال الجلسات فوريًا
          </Button>
        </Modal>
      )}

      {edit !== false && (
        <Modal
          title={edit ? "تعديل حساب المستخدم" : "إنشاء حساب مستخدم جديد"}
          onClose={() => setEdit(false)}
        >
          <form onSubmit={save}>
            <div className="form-grid">
              {edit === null && unlinkedEmployees.length > 0 && (
                <Field label="ربط بموظف مسجل مسبقاً (أو اتركه لإنشاء موظف جديد)">
                  <select
                    value={form.existingEmployeeRawId}
                    onChange={(e) => setForm({ ...form, existingEmployeeRawId: e.target.value })}
                  >
                    <option value="">— إنشاء ملف موظف جديد مع الحساب —</option>
                    {unlinkedEmployees.map((emp) => (
                      <option key={emp.id} value={emp.rawId}>
                        {emp.name} ({emp.employeeNumber})
                      </option>
                    ))}
                  </select>
                </Field>
              )}
              <Field label="اسم المستخدم *">
                <input
                  required
                  dir="ltr"
                  placeholder="مثال: m.ahmed"
                  disabled={Boolean(edit)}
                  value={form.username}
                  onChange={(e) => setForm({ ...form, username: e.target.value })}
                />
              </Field>
              {edit === null && !form.existingEmployeeRawId && (
                <Field label="الاسم الكامل للموظف *">
                  <input
                    required
                    placeholder="الاسم الثلاثي أو الرباعي..."
                    value={form.fullNameAr}
                    onChange={(e) => setForm({ ...form, fullNameAr: e.target.value })}
                  />
                </Field>
              )}
              {!form.existingEmployeeRawId && (
                <>
                  <Field label="الإدارة">
                    <select
                      disabled={Boolean(edit)}
                      value={form.departmentRawId}
                      onChange={(e) => {
                        const dep = e.target.value;
                        const firstSec =
                          data.sections.find((s) => s.departmentRawId === dep)?.rawId ?? "";
                        setForm({ ...form, departmentRawId: dep, sectionRawId: firstSec });
                      }}
                    >
                      {data.departments.map((d) => (
                        <option key={d.id} value={d.rawId}>
                          {d.name}
                        </option>
                      ))}
                    </select>
                  </Field>
                  <Field label="القسم (مصفّى حسب الإدارة)">
                    <select
                      disabled={Boolean(edit)}
                      value={form.sectionRawId}
                      onChange={(e) => setForm({ ...form, sectionRawId: e.target.value })}
                    >
                      <option value="">— بدون قسم محدد —</option>
                      {data.sections
                        .filter((s) => s.departmentRawId === form.departmentRawId)
                        .map((s) => (
                          <option key={s.id} value={s.rawId}>
                            {s.name}
                          </option>
                        ))}
                    </select>
                  </Field>
                </>
              )}
              <Field label="قالب الدور">
                <select
                  value={form.roleTemplateId}
                  onChange={(e) => {
                    const tpl = data.roleTemplates.find((r) => r.id === e.target.value);
                    setForm({
                      ...form,
                      roleTemplateId: e.target.value,
                      role: tpl?.nameAr ?? form.role,
                      rlsLevel: tpl?.defaultRlsScopeLevel ?? form.rlsLevel,
                      clearanceLevel: tpl?.defaultMaxClearance ?? form.clearanceLevel,
                      excludeFromInboxes: Boolean(
                        tpl?.roleCode === "ItSystemAdmin" || tpl?.roleCode === "AuditReviewer",
                      ),
                    });
                  }}
                >
                  {data.roleTemplates.map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.nameAr}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="نطاق عرض البيانات (RLS)">
                <select
                  value={form.rlsLevel}
                  onChange={(e) => setForm({ ...form, rlsLevel: Number(e.target.value) })}
                >
                  <option value={1}>القسم فقط</option>
                  <option value={2}>الإدارة</option>
                  <option value={3}>الإدارة والأقسام التابعة</option>
                  <option value={4}>كامل المؤسسة</option>
                </select>
              </Field>
              <Field label="سقف تصريح السرية">
                <select
                  value={form.clearanceLevel}
                  onChange={(e) => setForm({ ...form, clearanceLevel: Number(e.target.value) })}
                >
                  <option value={1}>عام</option>
                  <option value={2}>مقيد</option>
                  <option value={3}>سري</option>
                  <option value={4}>سري للغاية</option>
                </select>
              </Field>
              <Field label="حالة الحساب">
                <select
                  value={form.status}
                  onChange={(e) => setForm({ ...form, status: e.target.value })}
                >
                  {["نشط", "مجمّد"].map((s) => (
                    <option key={s}>{s}</option>
                  ))}
                </select>
              </Field>
            </div>
            <label
              style={{
                display: "flex",
                alignItems: "center",
                gap: 8,
                marginBlock: 10,
                fontSize: 13,
                cursor: "pointer",
              }}
            >
              <input
                type="checkbox"
                checked={form.excludeFromInboxes}
                onChange={(e) => setForm({ ...form, excludeFromInboxes: e.target.checked })}
              />
              <span>استبعاد من قوائم التوجيه والصناديق (حسابات تقنية المعلومات والرقابة فقط)</span>
            </label>

            <div
              style={{
                border: "1px solid var(--border, #d8dedb)",
                borderRadius: 10,
                padding: 12,
                marginBlock: 12,
                background: "var(--surface-soft, #f8faf9)",
              }}
            >
              <label
                style={{
                  display: "flex",
                  alignItems: "center",
                  gap: 8,
                  fontSize: 13,
                  fontWeight: 700,
                  cursor: "pointer",
                }}
              >
                <input
                  type="checkbox"
                  checked={form.isSigningEnabled}
                  onChange={(e) => setForm({ ...form, isSigningEnabled: e.target.checked })}
                />
                <span>تفعيل صلاحية التوقيع الإلكتروني والشهادة الرقمية (ECDSA PKI)</span>
              </label>

              {form.isSigningEnabled && (
                <div style={{ marginTop: 10 }}>
                  <div className="two-column">
                    <Field label="مستوى التفويض بالتوقيع *">
                      <select
                        value={form.signingAuthorityLevel}
                        onChange={(e) =>
                          setForm({ ...form, signingAuthorityLevel: Number(e.target.value) })
                        }
                      >
                        <option value={1}>مستوى 1 — توقيع مستند</option>
                        <option value={2}>مستوى 2 — اعتماد ومصادقة</option>
                        <option value={3}>مستوى 3 — ختم وتوجيه نهائي</option>
                      </select>
                    </Field>
                    <Field label="الختم الرسمي المرتبط">
                      <select
                        value={form.officialStampId}
                        onChange={(e) => setForm({ ...form, officialStampId: e.target.value })}
                      >
                        <option value="">بدون ختم رسمي</option>
                        {data.stamps
                          .filter((s) => s.isActive)
                          .map((s) => (
                            <option key={s.id} value={s.id}>
                              {s.nameAr} ({s.code})
                              {s.departmentNameAr ? ` — ${s.departmentNameAr}` : " — عام"}
                            </option>
                          ))}
                      </select>
                    </Field>
                  </div>
                  {(() => {
                    const chosenStamp = data.stamps.find((s) => s.id === form.officialStampId);
                    const targetDeptRawId =
                      (form.existingEmployeeRawId
                        ? data.employees.find((emp) => emp.rawId === form.existingEmployeeRawId)
                            ?.departmentRawId
                        : form.departmentRawId) || "";
                    if (
                      chosenStamp?.departmentId &&
                      targetDeptRawId &&
                      chosenStamp.departmentId !== targetDeptRawId
                    ) {
                      return (
                        <div className="alert danger" style={{ marginBlock: 8 }}>
                          تنبيه: الختم المختار ({chosenStamp.nameAr}) مخصّص لإدارة{" "}
                          <strong>{chosenStamp.departmentNameAr}</strong> وهي تختلف عن إدارة هذا
                          الموظف. تأكد من صحة الاختيار قبل الحفظ.
                        </div>
                      );
                    }
                    return null;
                  })()}
                  <div className="two-column">
                    <Field label="الصفة المطبوعة في ذيل التوقيع">
                      <input
                        placeholder="مثال: مدير عام الشؤون الإدارية"
                        value={form.printedTitleAr}
                        onChange={(e) => setForm({ ...form, printedTitleAr: e.target.value })}
                      />
                    </Field>
                    <Field label="رمز PIN التوقيع المؤقت (6-12 خانة)">
                      <input
                        type="password"
                        minLength={6}
                        maxLength={12}
                        dir="ltr"
                        placeholder={edit ? "اتركه فارغاً للإبقاء على الحالي" : "مثال: 654321"}
                        value={form.temporarySigningPin}
                        onChange={(e) => setForm({ ...form, temporarySigningPin: e.target.value })}
                      />
                    </Field>
                  </div>
                  <Field label="صورة التوقيع المرئي المفرّغ (PNG/JPEG اختياري)">
                    <input
                      type="file"
                      accept="image/png,image/jpeg,image/webp"
                      onChange={(e) => setSigFile(e.target.files?.[0] ?? null)}
                    />
                  </Field>
                  <label
                    style={{
                      display: "flex",
                      alignItems: "center",
                      gap: 8,
                      fontSize: 12,
                      cursor: "pointer",
                      marginTop: 6,
                    }}
                  >
                    <input
                      type="checkbox"
                      checked={form.mustChangeSigningPin}
                      onChange={(e) => setForm({ ...form, mustChangeSigningPin: e.target.checked })}
                    />
                    <span>إلزام المستخدم بتغيير رمز PIN المؤقت قبل أول توقيع فعلي</span>
                  </label>
                </div>
              )}
            </div>
            {edit === null && (
              <Field label="كلمة المرور الأولية *">
                <input
                  type="password"
                  required
                  minLength={6}
                  dir="ltr"
                  placeholder="6 خانات على الأقل (حروف أو أرقام أو خليط)..."
                  autoComplete="new-password"
                  value={form.password}
                  onChange={(e) => setForm({ ...form, password: e.target.value })}
                />
              </Field>
            )}
            <div className="alert">
              <ShieldCheck size={22} />
              <div>
                <strong>سياسة كلمة المرور</strong>
                <p>
                  6 خانات على الأقل (حروف أو أرقام أو خليط)، مع منع تكرار آخر 5 كلمات مرور وإجبار
                  التغيير عند أول دخول.
                </p>
              </div>
            </div>
            <div className="modal-actions">
              <Button secondary onClick={() => setEdit(false)}>
                إلغاء
              </Button>
              <Button type="submit">
                <CircleCheck size={15} /> حفظ الحساب في الخادم
              </Button>
            </div>
          </form>
        </Modal>
      )}

      {warning && (
        <Modal title="حماية الوصول المؤسسي" onClose={() => setWarning("")}>
          <div className="alert danger">
            <ShieldCheck size={28} />
            {warning}
          </div>
          <Button onClick={() => setWarning("")}>فهمت — إبقاء الحساب آمنًا</Button>
        </Modal>
      )}

      {sigPinModalUser && sigPinModalUser.rawId && (
        <Modal
          title={`إعادة تعيين PIN التوقيع — ${sigPinModalUser.username}`}
          onClose={() => setSigPinModalUser(null)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch(`/api/admin/signatures/users/${sigPinModalUser.rawId}/reset-pin`, {
                    method: "POST",
                    body: JSON.stringify({ temporaryPin: sigPinInput.trim() }),
                  }),
                `إعادة تعيين PIN التوقيع وفك القفل (${sigPinModalUser.username})`,
              ).then((ok) => {
                if (ok) {
                  setSigPinModalUser(null);
                  setSigPinInput("");
                  setView(null);
                }
              });
            }}
          >
            <Field label="رمز PIN المؤقت الجديد (6 إلى 12 خانة) *">
              <input
                required
                type="password"
                minLength={6}
                maxLength={12}
                dir="ltr"
                placeholder="مثال: 654321"
                value={sigPinInput}
                onChange={(e) => setSigPinInput(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setSigPinModalUser(null)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ PIN وفك القفل</Button>
            </div>
          </form>
        </Modal>
      )}

      {sigRevokeUser && sigRevokeUser.rawId && (
        <Modal
          title={`إيقاف / سحب الشهادة الرقمية — ${sigRevokeUser.username}`}
          onClose={() => setSigRevokeUser(null)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch(`/api/admin/signatures/users/${sigRevokeUser.rawId}/revoke`, {
                    method: "POST",
                    body: JSON.stringify({ reasonAr: sigRevokeReason.trim() }),
                  }),
                `سحب الشهادة الرقمية للمستخدم ${sigRevokeUser.username}`,
              ).then((ok) => {
                if (ok) {
                  setSigRevokeUser(null);
                  setSigRevokeReason("");
                  setView(null);
                }
              });
            }}
          >
            <Field label="سبب إيقاف / سحب الشهادة *">
              <input
                required
                placeholder="مثال: سحب تفويض التوقيع أو اشتباه اختراق"
                value={sigRevokeReason}
                onChange={(e) => setSigRevokeReason(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setSigRevokeUser(null)}>
                إلغاء
              </Button>
              <Button type="submit">سحب الشهادة</Button>
            </div>
          </form>
        </Modal>
      )}

      {sigRenewModalUser && sigRenewModalUser.rawId && (
        <Modal
          title={`تجديد الشهادة الرقمية — ${sigRenewModalUser.username}`}
          onClose={() => setSigRenewModalUser(null)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch(`/api/admin/signatures/users/${sigRenewModalUser.rawId}/renew`, {
                    method: "POST",
                    body: JSON.stringify({ temporaryPin: sigRenewPinInput.trim() }),
                  }),
                `تجديد الشهادة الرقمية للمستخدم ${sigRenewModalUser.username}`,
              ).then((ok) => {
                if (ok) {
                  setSigRenewModalUser(null);
                  setSigRenewPinInput("");
                  setView(null);
                }
              });
            }}
          >
            <Field label="رمز PIN مؤقت جديد للتجديد (6 إلى 12 خانة) *">
              <input
                required
                type="password"
                minLength={6}
                maxLength={12}
                dir="ltr"
                placeholder="أدخل رمزاً مؤقتاً يُبلّغ به الموظف"
                value={sigRenewPinInput}
                onChange={(e) => setSigRenewPinInput(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setSigRenewModalUser(null)}>
                إلغاء
              </Button>
              <Button type="submit">تجديد الشهادة</Button>
            </div>
          </form>
        </Modal>
      )}

      {resetPwdModalUser && resetPwdModalUser.rawId && (
        <Modal
          title={`فرض تغيير كلمة المرور — ${resetPwdModalUser.username}`}
          onClose={() => setResetPwdModalUser(null)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch(`/api/admin/users/${resetPwdModalUser.rawId}/reset-password`, {
                    method: "POST",
                    body: JSON.stringify({ temporaryPassword: resetPwdInput }),
                  }),
                `إعادة تعيين كلمة المرور وفرض التغيير (${resetPwdModalUser.username})`,
              ).then((ok) => {
                if (ok) {
                  setResetPwdModalUser(null);
                  setResetPwdInput("");
                  setView(null);
                }
              });
            }}
          >
            <Field label="كلمة المرور المؤقتة الجديدة (6 خانات على الأقل) *">
              <input
                required
                type="password"
                minLength={6}
                dir="ltr"
                placeholder="6 خانات على الأقل (حروف أو أرقام أو خليط)"
                value={resetPwdInput}
                onChange={(e) => setResetPwdInput(e.target.value)}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setResetPwdModalUser(null)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ وفرض التغيير عند الدخول</Button>
            </div>
          </form>
        </Modal>
      )}
    </>
  );
}
