import { useEffect, useState } from "react";
import {
  ShieldCheck,
  Copy,
  Check,
  UserRound,
  LockKeyhole,
  FolderClosed,
  CalendarDays,
  Plus,
  Pencil,
  Trash2,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { RoutingRulesPanel } from "./RoutingRulesPanel";
import {
  permissionTabs,
  actions,
  rolePermission,
  canChangeAdmin,
  type RoleTemplateRef,
  type User,
} from "../../lib/governance";
import {
  Button,
  Card,
  CardTitle,
  PageHead,
  Tabs,
  Toggle,
  Field,
  Modal,
  Badge,
  useFilters,
} from "./ui";

const RLS_CODES: Record<string, number> = {
  "القسم فقط": 1,
  الإدارة: 2,
  "الإدارة والفروع": 3,
  "كامل الجهة": 4,
};

const CLEARANCE_CODES: Record<string, number> = {
  عام: 1,
  مقيد: 2,
  سري: 3,
  "سري للغاية": 4,
};

export function Permissions() {
  const { data, executeApi, notify } = useAdmin();
  const { tab, selected, set } = useFilters();
  const [copy, setCopy] = useState(false);
  const [source, setSource] = useState("1");
  const [guard, setGuard] = useState(false);
  const [roleModal, setRoleModal] = useState<RoleTemplateRef | null | false>(false);
  const [roleForm, setRoleForm] = useState({
    code: "",
    nameAr: "",
    descriptionAr: "",
    defaultRlsScopeLevel: 2,
    defaultMaxClearance: 2,
    isAdminAppRole: false,
  });
  const [liveOverrides, setLiveOverrides] = useState<Record<string, boolean> | null>(null);
  const [liveYears, setLiveYears] = useState<string[] | null>(null);

  const selectedUser = data.users.find((u) => u.id === Number(selected)) ?? data.users[0];
  const selectedRawId = selectedUser?.rawId;

  useEffect(() => {
    setLiveOverrides(null);
    setLiveYears(null);
    if (!selectedRawId) return;

    let cancelled = false;
    void Promise.all([
      apiFetch<Array<{ permissionId: string; isGranted: boolean }>>(
        `/api/admin/governance/permission-overrides?userId=${encodeURIComponent(selectedRawId)}`,
      ).catch(() => []),
      apiFetch<Array<{ hijriYear: number; canRead: boolean; canRegister: boolean }>>(
        `/api/admin/users/${encodeURIComponent(selectedRawId)}/year-access`,
      ).catch(() => []),
    ]).then(([ovList, yrList]) => {
      if (cancelled) return;
      const nextOverrides: Record<string, boolean> = {};
      for (const ov of ovList) {
        const pDef = data.permissionDefs.find((p) => p.id === ov.permissionId);
        if (pDef) nextOverrides[`${pDef.tab}-${pDef.action}`] = ov.isGranted;
      }
      setLiveOverrides(nextOverrides);
      if (yrList.length > 0) {
        setLiveYears(yrList.filter((y) => y.canRead).map((y) => String(y.hijriYear)));
      }
    });

    return () => {
      cancelled = true;
    };
  }, [selectedRawId, data.permissionDefs]);

  if (data.users.length === 0) {
    return (
      <PageHead
        eyebrow="إدارة الوصول الهجين · SCR-26"
        title="الصلاحيات والوصول"
        description="جاري تحميل قائمة المستخدمين والأدوار من الخادم..."
      />
    );
  }

  const user = selectedUser!;
  const employee = data.employees.find((e) => e.id === user.employeeId);
  const activeTab = permissionTabs.includes(tab as (typeof permissionTabs)[number])
    ? tab
    : permissionTabs[0];
  const ti = permissionTabs.indexOf(activeTab as (typeof permissionTabs)[number]);

  const userOverrides = liveOverrides ?? user.overrides;
  const userYears = liveYears ?? user.years;

  const baseRolePermission = (u: User, t: number, a: number): boolean => {
    const pDef = data.permissionDefs.find((p) => p.tab === t && p.action === a);
    const tpl = data.roleTemplates.find((r) => r.id === u.roleRawId || r.nameAr === u.role);
    if (pDef && tpl?.grantedPermissionCodes?.length) {
      return tpl.grantedPermissionCodes.includes(pDef.permissionCode);
    }
    return rolePermission(u.role, t, a);
  };

  const effective = (u: User, t: number, a: number) =>
    userOverrides[`${t}-${a}`] ?? baseRolePermission(u, t, a);

  const updateUserAccess = async (
    patch: {
      roleTemplateId?: string;
      rlsLevel?: number;
      clearanceLevel?: number;
      roleName?: string;
    },
    label: string,
  ) => {
    await executeApi(
      () =>
        apiFetch(`/api/admin/users/${user.rawId}`, {
          method: "PUT",
          body: JSON.stringify({
            roleTemplateId: patch.roleTemplateId ?? user.roleRawId,
            rlsScopeLevel: patch.rlsLevel ?? user.rlsLevel ?? 2,
            maxClearanceLevel: patch.clearanceLevel ?? user.clearanceLevel ?? 1,
            isAdminAppAllowed: patch.roleName
              ? patch.roleName === "مسؤول نظام IT"
              : Boolean(user.isAdminAppAllowed),
            isActive: user.status === "نشط",
            excludeFromInboxes: Boolean(user.excludeFromInboxes),
          }),
        }),
      label,
    );
  };

  const applyPermissionOverride = async (tabIdx: number, actionIdx: number, isGranted: boolean) => {
    const perm = data.permissionDefs.find((p) => p.tab === tabIdx && p.action === actionIdx);
    if (!perm || !user.rawId) {
      notify("تم تسجيل الطلب للصلاحية");
      return;
    }

    const ok = await executeApi(
      () =>
        apiFetch("/api/admin/governance/permission-overrides", {
          method: "POST",
          body: JSON.stringify({
            userId: user.rawId,
            permissionId: perm.id,
            isGranted,
            reasonAr: `تخصيص من بوابة الحوكمة (${perm.permissionCode})`,
            expiresAtUtc: null,
          }),
        }),
      `تخصيص صلاحية ${actions[actionIdx]}`,
    );
    if (ok) {
      setLiveOverrides((prev) => ({
        ...(prev ?? user.overrides),
        [`${tabIdx}-${actionIdx}`]: isGranted,
      }));
    }
  };

  const toggleUserYear = async (yearStr: string) => {
    if (!user.rawId) return;
    const yr = Number(yearStr);
    const hasYear = userYears.includes(yearStr);
    const nextYears = hasYear ? userYears.filter((y) => y !== yearStr) : [...userYears, yearStr];
    const ok = await executeApi(
      () =>
        apiFetch(`/api/admin/users/${user.rawId}/year-access`, {
          method: "PUT",
          body: JSON.stringify({
            years: nextYears.map((y) => ({
              hijriYear: Number(y),
              canRead: true,
              canRegister: Number(y) >= 1448 && !user.excludeFromInboxes,
            })),
          }),
        }),
      hasYear ? `إلغاء وصول سنة ${yr} هـ` : `منح وصول سنة ${yr} هـ`,
    );
    if (ok) setLiveYears(nextYears);
  };

  const src = data.users.find((u) => u.id === Number(source));

  return (
    <>
      <PageHead
        eyebrow="إدارة الوصول الهجين · SCR-26"
        title="الصلاحيات والوصول"
        description="قوالب الأدوار مع التخصيص الفردي الدقيق عبر ٦ تبويبات × ٦ إجراءات (شاملة التوقيع الإلكتروني) ونطاق RLS."
      >
        <Button
          secondary
          onClick={() => {
            setSource(String(data.users.find((u) => u.id !== user.id)?.id ?? 1));
            setCopy(true);
          }}
        >
          <Copy size={14} /> نسخ الصلاحيات من مستخدم
        </Button>
      </PageHead>

      <div className="alert" style={{ marginBottom: 14 }}>
        <span>
          <strong>كيف تضبط الصلاحيات في 4 خطوات بسيطة؟</strong> <strong>(1)</strong> اختر المستخدم
          المستهدف. <strong>(2)</strong> اختر <strong>قالب الدور الأساسي</strong> (مجموعة صلاحيات
          جاهزة). <strong>(3)</strong> استخدم مفاتيح التبديل بالأسفل فقط إذا أردت منح أو سحب إجراء
          معيّن لهذا المستخدم وحده (<strong>تخصيص فردي</strong>). <strong>(4)</strong> حدّد{" "}
          <strong>من يرى معاملاتهم (RLS)</strong> و<strong>مستوى السرية</strong> و
          <strong>السنوات الهجرية</strong> المسموح بقراءتها.
        </span>
      </div>

      <Card className="permission-user">
        <div className="user-cell">
          <div className="avatar">
            <UserRound size={20} />
          </div>
          <div>
            <strong>{employee?.name ?? user.username}</strong>
            <small dir="ltr">{user.username}</small>
          </div>
        </div>
        <Field label="المستخدم المستهدف">
          <select value={user.id} onChange={(e) => set("selected", e.target.value)}>
            {data.users.map((u) => (
              <option key={u.id} value={u.id}>
                {data.employees.find((e) => e.id === u.employeeId)?.name ?? u.username} —{" "}
                {u.username}
              </option>
            ))}
          </select>
        </Field>
        <Badge tone="warning">{user.role}</Badge>
      </Card>

      <Card>
        <CardTitle
          title="قوالب الأدوار الوظيفية بالخادم"
          subtitle="أنشئ أدواراً مخصصة لمؤسستك أو عدّل القوالب القائمة وأسندها للمستخدم"
        >
          <Button
            onClick={() => {
              setRoleForm({
                code: `Role_${Date.now().toString().slice(-4)}`,
                nameAr: "",
                descriptionAr: "",
                defaultRlsScopeLevel: 2,
                defaultMaxClearance: 2,
                isAdminAppRole: false,
              });
              setRoleModal(null);
            }}
          >
            <Plus size={14} /> إنشاء دور جديد
          </Button>
        </CardTitle>
        <div className="role-grid">
          {data.roleTemplates.map((tpl) => (
            <div
              className={`role-card ${user.roleRawId === tpl.id ? "selected" : ""}`}
              key={tpl.id}
            >
              <button
                type="button"
                style={{ all: "unset", cursor: "pointer", display: "grid", gap: 4, width: "100%" }}
                onClick={() => {
                  if (!canChangeAdmin(data.users, user.id, user.status, tpl.nameAr)) {
                    setGuard(true);
                    return;
                  }
                  void updateUserAccess(
                    {
                      roleTemplateId: tpl.id,
                      roleName: tpl.roleCode === "ItSystemAdmin" ? "مسؤول نظام IT" : tpl.nameAr,
                    },
                    `تعيين قالب الدور: ${tpl.nameAr}`,
                  );
                }}
              >
                <ShieldCheck size={23} />
                <span>{tpl.nameAr}</span>
                <small>{tpl.grantedPermissionCodes?.length ?? 0} صلاحية أساسية</small>
                {user.roleRawId === tpl.id && <Check size={14} />}
              </button>
              <div style={{ display: "flex", gap: 6, marginTop: 8 }}>
                <button
                  type="button"
                  className="row-action"
                  aria-label={`تعديل ${tpl.nameAr}`}
                  onClick={() => {
                    setRoleForm({
                      code: tpl.roleCode,
                      nameAr: tpl.nameAr,
                      descriptionAr: tpl.descriptionAr ?? "",
                      defaultRlsScopeLevel: tpl.defaultRlsScopeLevel ?? 2,
                      defaultMaxClearance: tpl.defaultMaxClearance ?? 2,
                      isAdminAppRole: Boolean(tpl.isAdminAppRole),
                    });
                    setRoleModal(tpl);
                  }}
                >
                  <Pencil size={12} />
                </button>
                {!tpl.isSystemBuiltIn && (
                  <button
                    type="button"
                    className="row-action"
                    aria-label={`حذف ${tpl.nameAr}`}
                    onClick={() =>
                      void executeApi(
                        () => apiFetch(`/api/admin/roles/${tpl.id}`, { method: "DELETE" }),
                        `حذف قالب الدور ${tpl.nameAr}`,
                      )
                    }
                  >
                    <Trash2 size={12} />
                  </button>
                )}
              </div>
            </div>
          ))}
        </div>
      </Card>

      <Card className="spaced">
        <CardTitle
          title="التخصيص الفردي عبر ٦ تبويبات"
          subtitle="يتم الحفظ الفوري مباشرة في iam.UserPermissionOverrides بالخادم"
        >
          <Badge tone="neutral">{Object.keys(userOverrides).length} تخصيصات نشطة</Badge>
        </CardTitle>
        <Tabs items={[...permissionTabs]} />
        <div className="permission-matrix">
          <div className="matrix-header">
            <span>الإجراء / النطاق</span>
            <span>قالب الدور الأساسي</span>
            <span>الصلاحية الفعلية</span>
            <span>نوع الإسناد</span>
          </div>
          {actions.map((a, ai) => {
            if (
              ai === 5 &&
              ((data.permissionDefs.length > 0 &&
                !data.permissionDefs.some((p) => p.tab === ti && p.action === ai)) ||
                (data.permissionDefs.length === 0 && ti !== 1))
            ) {
              return null;
            }
            const base = baseRolePermission(user, ti, ai);
            const actual = effective(user, ti, ai);
            return (
              <div className="matrix-row" key={a}>
                <div>
                  <strong>{a}</strong>
                  <small>{activeTab}</small>
                </div>
                <Badge tone={base ? "success" : "neutral"}>{base ? "مسموح" : "غير مسموح"}</Badge>
                <Toggle
                  label={`${a} — ${activeTab}`}
                  checked={actual}
                  onChange={(v) => void applyPermissionOverride(ti, ai, v)}
                />
                <Badge tone={actual !== base ? "warning" : "neutral"}>
                  {actual !== base ? "تخصيص فردي" : "موروث من القالب"}
                </Badge>
              </div>
            );
          })}
        </div>
      </Card>

      <div className="two-column spaced">
        <Card>
          <CardTitle title="نطاق أمن الصفوف RLS" subtitle="حدد نطاق السجلات المرئية للمستخدم" />
          <div className="rls-grid">
            {(["القسم فقط", "الإدارة", "الإدارة والفروع", "كامل الجهة"] as const).map((r, i) => (
              <button
                className={`rls-card ${user.rls === r ? "selected" : ""}`}
                key={r}
                onClick={() =>
                  void updateUserAccess({ rlsLevel: RLS_CODES[r] }, "تحديث نطاق أمن الصفوف RLS")
                }
              >
                <UserRound size={20} />
                <strong>{r}</strong>
                <small>
                  {["القسم فقط", "الإدارة الحالية", "الإدارة والفروع التابعة", "كامل الجهة"][i]}
                </small>
              </button>
            ))}
          </div>
          <div className="settings-padding">
            <Field label="مستوى تصريح السرية">
              <select
                value={user.clearance}
                onChange={(e) =>
                  void updateUserAccess(
                    { clearanceLevel: CLEARANCE_CODES[e.target.value] ?? 1 },
                    "تحديث تصريح السرية",
                  )
                }
              >
                {["عام", "مقيد", "سري", "سري للغاية"].map((c) => (
                  <option key={c}>{c}</option>
                ))}
              </select>
            </Field>
          </div>
        </Card>

        <Card>
          <CardTitle
            title="السنوات الهجرية ومجلدات الأرشيف"
            subtitle="السنوات المغلقة متاحة للقراءة فقط"
          />
          <div className="settings-padding">
            {data.years.map((y) => (
              <div className="setting-row" key={y.id}>
                <div>
                  <CalendarDays size={17} />
                  <span>{y.name} هـ</span>
                  <Badge tone={y.detail === "نشطة" ? "success" : "neutral"}>{y.detail}</Badge>
                </div>
                <Toggle
                  label={`وصول سنة ${y.name}`}
                  checked={userYears.includes(y.name)}
                  onChange={() => void toggleUserYear(y.name)}
                />
              </div>
            ))}
            <div className="alert" style={{ marginTop: 10 }}>
              <FolderClosed size={17} />
              <span>
                صلاحيات <strong>المجلدات الموضوعية للأرشيف</strong> تُدار لكل مجلد على حدة داخل شاشة
                «أرشيف الصناديق» في تطبيق الموظفين وفق سياسة الإدارة المالكة للمجلد.
              </span>
            </div>
          </div>
        </Card>
      </div>

      {copy && (
        <Modal wide title="نسخ الصلاحيات ونطاق الوصول — معاينة" onClose={() => setCopy(false)}>
          <Field label="المستخدم المصدر">
            <select value={source} onChange={(e) => setSource(e.target.value)}>
              {data.users
                .filter((u) => u.id !== user.id)
                .map((u) => (
                  <option key={u.id} value={u.id}>
                    {data.employees.find((e) => e.id === u.employeeId)?.name ?? u.username} —{" "}
                    {u.role}
                  </option>
                ))}
            </select>
          </Field>
          {src && src.id !== user.id && (
            <div className="copy-diff">
              <div>
                <h3>القالب</h3>
                <p>
                  {user.role} ← {src.role}
                </p>
              </div>
              <div>
                <h3>نطاق أمن الصفوف</h3>
                <p>
                  {user.rls} ← {src.rls}
                </p>
              </div>
              <div>
                <h3>تصريح السرية</h3>
                <p>
                  {user.clearance} ← {src.clearance}
                </p>
              </div>
              <div>
                <h3>السنوات</h3>
                <p>{src.years.join("، ")} هـ</p>
              </div>
            </div>
          )}
          <div className="modal-actions">
            <Button secondary onClick={() => setCopy(false)}>
              إلغاء
            </Button>
            <Button
              disabled={!src || src.id === user.id}
              onClick={() => {
                if (!src) return;
                void updateUserAccess(
                  {
                    roleTemplateId: src.roleRawId,
                    rlsLevel: src.rlsLevel,
                    clearanceLevel: src.clearanceLevel,
                    isAdminAppAllowed: src.isAdminAppAllowed,
                  },
                  "نسخ الصلاحيات ونطاقات الوصول",
                )
                  .then(async (ok) => {
                    if (ok && user.rawId && src.years.length > 0) {
                      await apiFetch(`/api/admin/users/${user.rawId}/year-access`, {
                        method: "PUT",
                        body: JSON.stringify(
                          src.years.map((y) => ({
                            hijriYear: Number(y),
                            canRead: true,
                            canRegister: !user.excludeFromInboxes,
                          })),
                        ),
                      });
                    }
                  })
                  .then(() => setCopy(false));
              }}
            >
              تأكيد نسخ الصلاحيات
            </Button>
          </div>
        </Modal>
      )}

      {guard && (
        <Modal title="حماية آخر مسؤول نظام" onClose={() => setGuard(false)}>
          <div className="alert danger">
            <LockKeyhole size={24} /> BR-09: لا يمكن إزالة دور آخر مسؤول نظام نشط.
          </div>
          <Button onClick={() => setGuard(false)}>فهمت</Button>
        </Modal>
      )}

      {roleModal !== false && (
        <Modal
          title={roleModal ? `تعديل قالب الدور: ${roleModal.nameAr}` : "إنشاء قالب دور وظيفي جديد"}
          onClose={() => setRoleModal(false)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              if (roleModal) {
                void executeApi(
                  () =>
                    apiFetch(`/api/admin/roles/${roleModal.id}`, {
                      method: "PUT",
                      body: JSON.stringify({
                        nameAr: roleForm.nameAr.trim(),
                        descriptionAr: roleForm.descriptionAr.trim(),
                        defaultRlsScopeLevel: roleForm.defaultRlsScopeLevel,
                        defaultMaxClearance: roleForm.defaultMaxClearance,
                        isAdminAppRole: roleForm.isAdminAppRole,
                      }),
                    }),
                  "تحديث قالب الدور الوظيفي",
                ).then((ok) => {
                  if (ok) setRoleModal(false);
                });
              } else {
                void executeApi(
                  () =>
                    apiFetch("/api/admin/roles", {
                      method: "POST",
                      body: JSON.stringify({
                        code: roleForm.code.trim(),
                        nameAr: roleForm.nameAr.trim(),
                        descriptionAr: roleForm.descriptionAr.trim() || roleForm.nameAr.trim(),
                        defaultRlsScopeLevel: roleForm.defaultRlsScopeLevel,
                        defaultMaxClearance: roleForm.defaultMaxClearance,
                        isAdminAppRole: roleForm.isAdminAppRole,
                        permissionIds: data.permissionDefs
                          .filter((p) => p.action === 0)
                          .map((p) => p.id),
                      }),
                    }),
                  "إنشاء قالب دور جديد",
                ).then((ok) => {
                  if (ok) setRoleModal(false);
                });
              }
            }}
          >
            <div className="form-grid">
              <Field label="الرمز البرمجي *">
                <input
                  required
                  dir="ltr"
                  disabled={Boolean(roleModal)}
                  value={roleForm.code}
                  onChange={(e) => setRoleForm({ ...roleForm, code: e.target.value })}
                />
              </Field>
              <Field label="المسمى الوظيفي بالعربية *">
                <input
                  required
                  value={roleForm.nameAr}
                  onChange={(e) => setRoleForm({ ...roleForm, nameAr: e.target.value })}
                />
              </Field>
              <Field label="نطاق RLS الافتراضي">
                <select
                  value={roleForm.defaultRlsScopeLevel}
                  onChange={(e) =>
                    setRoleForm({ ...roleForm, defaultRlsScopeLevel: Number(e.target.value) })
                  }
                >
                  <option value={1}>القسم فقط</option>
                  <option value={2}>الإدارة</option>
                  <option value={3}>الإدارة والأقسام التابعة</option>
                  <option value={4}>على مستوى المؤسسة</option>
                </select>
              </Field>
              <Field label="تصريح السرية الافتراضي">
                <select
                  value={roleForm.defaultMaxClearance}
                  onChange={(e) =>
                    setRoleForm({ ...roleForm, defaultMaxClearance: Number(e.target.value) })
                  }
                >
                  <option value={1}>عام</option>
                  <option value={2}>مقيد</option>
                  <option value={3}>سري</option>
                  <option value={4}>سري للغاية</option>
                </select>
              </Field>
            </div>
            <Field label="الوصف">
              <input
                value={roleForm.descriptionAr}
                onChange={(e) => setRoleForm({ ...roleForm, descriptionAr: e.target.value })}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setRoleModal(false)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ الدور في الخادم</Button>
            </div>
          </form>
        </Modal>
      )}

      <RoutingRulesPanel />
    </>
  );
}
