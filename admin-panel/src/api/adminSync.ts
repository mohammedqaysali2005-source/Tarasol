import { apiFetch } from "./client";
import {
  createDefaultBranding,
  createEmptyAdminData,
  type AdminData,
  type AdminReportConfig,
  type AdminSignatureProfileRef,
  type AuthorityBranding,
  type Audit,
  type Backup,
  type DailyLoginStat,
  type Delegation,
  type DlpWatermarkPolicy,
  type ForensicTraceReport,
  type LabelTemplateRef,
  type LetterTemplateRef,
  type OfficialStampRef,
  type Department,
  type Employee,
  type Item,
  type PermissionDefRef,
  type RoleTemplateRef,
  type Section,
  type Session,
  type User,
  type UserYearAccessRef,
} from "../lib/governance";

export interface OpsSummaryPayload {
  activeSessions: number;
  pendingOutbox: number;
  failedLogins24h: number;
  diskUsedPercent: number;
  diskFreeGb: number;
  recentJobs: Array<{
    id: string;
    jobName: string;
    status: string;
    startedAtUtc: string;
    details?: string;
  }>;
  recentBackups: Array<{
    id: string;
    backupType: string;
    startedAtUtc: string;
    sizeMb?: number;
    verificationStatus?: string;
  }>;
}

interface RawDept {
  id: string;
  code: string;
  nameAr: string;
  parentDepartmentId?: string | null;
  managerEmployeeId?: string | null;
  sections?: Array<{
    id: string;
    code: string;
    nameAr: string;
    departmentId: string;
    headEmployeeId?: string | null;
  }>;
}

interface RawEmployee {
  id: string;
  employeeNumber: string;
  fullNameAr: string;
  jobTitleAr: string;
  departmentId: string;
  sectionId?: string | null;
  phone?: string | null;
  email?: string | null;
  isActive?: boolean;
  hasUserAccount?: boolean;
  openReferralsCount?: number;
}

interface RawUser {
  id: string;
  employeeId: string;
  username: string;
  fullNameAr: string;
  departmentId: string;
  sectionId?: string | null;
  roleTemplateId: string;
  roleCode: string;
  roleNameAr: string;
  rlsScopeLevel: number;
  maxClearanceLevel: number;
  isAdminAppAllowed: boolean;
  isActive: boolean;
  mustChangePassword: boolean;
  excludeFromInboxes: boolean;
  failedLoginAttempts: number;
  lockoutEndUtc?: string | null;
  lastLoginAtUtc?: string | null;
  forensicTraceCode?: string | null;
  isSigningEnabled?: boolean;
  signingAuthorityLevel?: number;
  certificateSerial?: string | null;
  certificateStatus?: number;
  printedTitleAr?: string | null;
  officialStampId?: string | null;
  hasVisualSignature?: boolean;
  mustChangeSigningPin?: boolean;
}

const RLS_LABELS: Record<number, string> = {
  1: "القسم فقط",
  2: "الإدارة",
  3: "الإدارة والفروع",
  4: "كامل الجهة",
};

const CLEARANCE_LABELS: Record<number, string> = {
  1: "عام",
  2: "مقيد",
  3: "سري",
  4: "سري للغاية",
};

const ROLE_AR_TO_UI: Record<string, string> = {
  ItSystemAdmin: "مسؤول نظام IT",
  ExecutiveLeadership: "قيادة عليا",
  DepartmentManager: "مدير إدارة",
  Archivist: "أمين أرشيف",
  RegistryClerk: "موظف قيد",
  AuditReviewer: "مراقب تدقيق",
};

const SLA_PRIORITY_LABELS: Record<number, string> = {
  1: "عادي",
  2: "مهم",
  3: "عاجل",
  4: "عاجل جداً",
};

export async function fetchPublicBranding(): Promise<AuthorityBranding> {
  try {
    return await apiFetch<AuthorityBranding>("/api/directory/branding");
  } catch {
    return createDefaultBranding();
  }
}

export async function fetchOpsLoginActivity(days: 7 | 30 = 7): Promise<DailyLoginStat[]> {
  try {
    return await apiFetch<DailyLoginStat[]>(`/api/ops/login-activity?days=${days}`);
  } catch {
    return [];
  }
}

export async function fetchDlpPolicy(): Promise<DlpWatermarkPolicy> {
  try {
    return await apiFetch<DlpWatermarkPolicy>("/api/admin/config/dlp");
  } catch {
    return {
      watermarkMode: "TraceCodeOnly",
      gridTileOpacity: 0.14,
      watermarkGridDensity: "4x6",
      gridCols: 4,
      gridRows: 6,
    };
  }
}

export async function saveDlpPolicy(payload: {
  watermarkMode: DlpWatermarkPolicy["watermarkMode"];
  gridTileOpacity: number;
  watermarkGridDensity: string;
}): Promise<DlpWatermarkPolicy> {
  return apiFetch<DlpWatermarkPolicy>("/api/admin/config/dlp", {
    method: "PUT",
    body: JSON.stringify(payload),
  });
}

export async function fetchForensicTrace(code: string): Promise<ForensicTraceReport> {
  const trimmed = code.trim();
  return apiFetch<ForensicTraceReport>(
    `/api/audit/forensic-trace?code=${encodeURIComponent(trimmed)}`,
  );
}

export async function fetchFullAdminSnapshot(): Promise<{
  data: AdminData;
  ops: OpsSummaryPayload | null;
  healthy: boolean;
}> {
  const base = createEmptyAdminData();

  const safe = async <T>(p: Promise<T>, fallback: T): Promise<T> => {
    try {
      return await p;
    } catch {
      return fallback;
    }
  };

  const [
    rawDepts,
    rawEmps,
    rawUsers,
    rawRoles,
    rawPerms,
    rawApprovals,
    rawFiscalYears,
    rawHolidays,
    rawSla,
    rawEntities,
    rawLookups,
    rawHijriRules,
    rawSettings,
    rawAuditLogs,
    rawLoginLogs,
    rawLoginStats,
    rawSessions,
    rawOverrides,
    rawBranding,
    rawLetterTemplates,
    rawLabelTemplates,
    rawReportConfigs,
    rawStamps,
    rawSignatureProfiles,
    rawDelegations,
    opsSummary,
    healthCheck,
  ] = await Promise.all([
    safe(apiFetch<RawDept[]>("/api/admin/governance/departments"), []),
    safe(
      apiFetch<RawEmployee[]>("/api/admin/employees").catch(() =>
        apiFetch<RawEmployee[]>("/api/directory/employees?inboxEligibleOnly=false"),
      ),
      [],
    ),
    safe(apiFetch<RawUser[]>("/api/admin/users"), []),
    safe(
      apiFetch<
        Array<{
          id: string;
          code: string;
          nameAr: string;
          descriptionAr?: string;
          defaultRlsScopeLevel?: number;
          defaultMaxClearance?: number;
          isAdminAppRole?: boolean;
          isSystemBuiltIn?: boolean;
          grantedPermissionCodes?: string[];
        }>
      >("/api/admin/roles"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          code: string;
          tab: number;
          action: number;
          nameAr: string;
        }>
      >("/api/admin/roles/permissions"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          requestType: number;
          targetEntityName: string;
          justificationAr: string;
          status: number;
          requestedByNameAr?: string;
          requestedByUserId?: string;
          requestedAtUtc?: string;
          reviewNotesAr?: string;
        }>
      >("/api/admin/governance/change-requests"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          hijriYear: number;
          isActive: boolean;
          isClosed: boolean;
          correspondenceCount?: number;
        }>
      >("/api/admin/config/fiscal-years"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          nameAr: string;
          holidayDateGregorian: string;
        }>
      >("/api/admin/config/holidays"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          priority: number;
          direction?: number | null;
          targetResponseWorkdays: number;
          warningThresholdPercent?: number;
          escalationToManagerWorkdays?: number;
          escalationToExecutiveWorkdays?: number;
          isActive?: boolean;
        }>
      >("/api/admin/config/sla-policies"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          code: string;
          nameAr: string;
          entityTypeAr: string;
          isActive: boolean;
        }>
      >("/api/directory/external-entities"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          category: string;
          code: string;
          nameAr: string;
          displayOrder?: number;
          isActive?: boolean;
        }>
      >("/api/admin/config/lookups").catch(() =>
        apiFetch<Array<{ id: string; category: string; code: string; nameAr: string }>>(
          "/api/directory/lookups",
        ),
      ),
      [],
    ),
    safe(apiFetch<Array<{ offsetDays: number }>>("/api/admin/config/hijri-rules"), []),
    safe(apiFetch<Array<{ key: string; value: string }>>("/api/admin/config/settings"), []),
    safe(
      apiFetch<{
        items: Array<{
          id: string;
          actionType: string;
          entityName: string;
          username?: string;
          ipAddress?: string;
          occurredAtUtc: string;
          oldValuesJson?: string;
          newValuesJson?: string;
        }>;
      }>("/api/audit/logs?page=1&pageSize=60"),
      { items: [] },
    ),
    safe(
      apiFetch<{
        items: Array<{
          id: string;
          usernameAttempted?: string;
          username?: string;
          succeeded: boolean;
          failureReason?: string;
          ipAddress?: string;
          occurredAtUtc: string;
        }>;
      }>("/api/audit/login-logs?page=1&pageSize=200"),
      { items: [] },
    ),
    safe(
      apiFetch<DailyLoginStat[]>("/api/ops/login-activity?days=30")
        .then((rows) =>
          Array.isArray(rows) ? rows : apiFetch<DailyLoginStat[]>("/api/audit/login-stats?days=30"),
        )
        .catch(() => apiFetch<DailyLoginStat[]>("/api/audit/login-stats?days=30")),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          userId: string;
          username: string;
          clientApp: string;
          deviceName: string;
          ipAddress: string;
        }>
      >("/api/admin/users/sessions"),
      [],
    ),
    safe(
      apiFetch<
        Array<{
          id: string;
          userId: string;
          permissionId: string;
          permissionCode: string;
          isGranted: boolean;
        }>
      >("/api/admin/governance/permission-overrides"),
      [],
    ),
    safe(
      apiFetch<AuthorityBranding>("/api/admin/config/branding").catch(() => fetchPublicBranding()),
      createDefaultBranding(),
    ),
    safe(apiFetch<LetterTemplateRef[]>("/api/admin/config/letter-templates"), []),
    safe(apiFetch<LabelTemplateRef[]>("/api/admin/config/label-templates"), []),
    safe(apiFetch<AdminReportConfig[]>("/api/admin/config/reports"), []),
    safe(apiFetch<OfficialStampRef[]>("/api/admin/signatures/stamps"), []),
    safe(apiFetch<AdminSignatureProfileRef[]>("/api/admin/signatures/profiles"), []),
    safe(
      apiFetch<
        Array<{
          id: string;
          delegatorUserId: string;
          delegatorNameAr: string;
          delegateUserId: string;
          delegateNameAr: string;
          departmentId: string;
          departmentNameAr: string;
          startDateUtc: string;
          endDateUtc: string;
          includesSigningAuthority: boolean;
          includesRoutingReply?: boolean;
          reasonAr: string;
          isCancelled: boolean;
        }>
      >("/api/admin/governance/delegations"),
      [],
    ),
    safe(apiFetch<OpsSummaryPayload | null>("/api/ops/summary"), null),
    safe(
      apiFetch<string>("/health").then(() => true),
      false,
    ),
  ]);

  const userYearEntries = await Promise.all(
    rawUsers.map(async (u) => {
      const items = await safe(
        apiFetch<UserYearAccessRef[]>(`/api/admin/users/${u.id}/year-access`),
        [],
      );
      return [u.id, items] as const;
    }),
  );
  const yearAccessByUser = new Map<string, UserYearAccessRef[]>(userYearEntries);

  const deptNumMap = new Map<string, number>();
  const secNumMap = new Map<string, number>();
  const empNumMap = new Map<string, number>();

  const departments: Department[] = rawDepts.map((d, i) => {
    deptNumMap.set(d.id, i + 1);
    return {
      id: i + 1,
      rawId: d.id,
      code: d.code,
      name: d.nameAr,
      parentDepartmentRawId: d.parentDepartmentId ?? null,
      managerEmployeeRawId: d.managerEmployeeId ?? null,
    };
  });

  const sections: Section[] = [];
  let secIdx = 1;
  for (const d of rawDepts) {
    const depIdNum = deptNumMap.get(d.id) ?? 1;
    for (const s of d.sections ?? []) {
      secNumMap.set(s.id, secIdx);
      sections.push({
        id: secIdx++,
        rawId: s.id,
        code: s.code,
        departmentId: depIdNum,
        departmentRawId: d.id,
        name: s.nameAr,
        manager: "رئيس القسم",
        headEmployeeRawId: s.headEmployeeId ?? null,
      });
    }
  }

  const empMapForMgr = new Map<string, string>(rawEmps.map((e) => [e.id, e.fullNameAr]));
  for (const s of sections) {
    if (s.headEmployeeRawId && empMapForMgr.has(s.headEmployeeRawId)) {
      s.manager = empMapForMgr.get(s.headEmployeeRawId)!;
    }
  }

  const employees: Employee[] = rawEmps.map((e, i) => {
    empNumMap.set(e.id, i + 1);
    return {
      id: i + 1,
      rawId: e.id,
      employeeNumber: e.employeeNumber,
      name: e.fullNameAr,
      jobTitleAr: e.jobTitleAr,
      sectionId: (e.sectionId ? secNumMap.get(e.sectionId) : undefined) ?? 0,
      departmentRawId: e.departmentId,
      sectionRawId: e.sectionId ?? undefined,
      phone: e.phone ?? null,
      email: e.email ?? null,
      referrals: e.openReferralsCount ?? 0,
      archived: e.isActive === false,
      hasUserAccount: e.hasUserAccount,
    };
  });

  const permLookup = new Map(rawPerms.map((p) => [p.id, p]));
  const overridesByUser = new Map<string, Record<string, boolean>>();
  for (const ov of rawOverrides) {
    const pDef = permLookup.get(ov.permissionId);
    if (!pDef) continue;
    const map = overridesByUser.get(ov.userId) ?? {};
    map[`${pDef.tab}-${pDef.action}`] = ov.isGranted;
    overridesByUser.set(ov.userId, map);
  }

  const users: User[] = rawUsers.map((u, i) => {
    const yAccess = yearAccessByUser.get(u.id) ?? [];
    const readableYears = yAccess.filter((y) => y.canRead).map((y) => String(y.hijriYear));
    return {
      id: i + 1,
      rawId: u.id,
      username: u.username,
      employeeId: empNumMap.get(u.employeeId) ?? i + 1,
      employeeRawId: u.employeeId,
      role: ROLE_AR_TO_UI[u.roleCode] ?? u.roleNameAr,
      roleRawId: u.roleTemplateId,
      status: !u.isActive
        ? "مجمّد"
        : u.lockoutEndUtc && new Date(u.lockoutEndUtc).getTime() > Date.now()
          ? "مقفل مؤقتًا"
          : "نشط",
      lastLogin: u.lastLoginAtUtc
        ? u.lastLoginAtUtc.replace("T", " ").slice(0, 16)
        : "لم يسجل الدخول",
      reset: u.mustChangePassword,
      rls: RLS_LABELS[u.rlsScopeLevel] ?? "الإدارة",
      rlsLevel: u.rlsScopeLevel,
      clearance: CLEARANCE_LABELS[u.maxClearanceLevel] ?? "عام",
      clearanceLevel: u.maxClearanceLevel,
      years: readableYears,
      yearAccess: yAccess,
      folders: ["الأرشيف العام"],
      overrides: overridesByUser.get(u.id) ?? {},
      isAdminAppAllowed: u.isAdminAppAllowed,
      excludeFromInboxes: u.excludeFromInboxes,
      forensicTraceCode: u.forensicTraceCode ?? "",
      isSigningEnabled: Boolean(u.isSigningEnabled),
      signingAuthorityLevel: u.signingAuthorityLevel ?? 0,
      certificateSerial: u.certificateSerial ?? null,
      certificateStatus: u.certificateStatus ?? 0,
      printedTitleAr: u.printedTitleAr ?? null,
      officialStampId: u.officialStampId ?? null,
      hasVisualSignature: Boolean(u.hasVisualSignature),
      mustChangeSigningPin: Boolean(u.mustChangeSigningPin),
    };
  });

  const parseJsonObj = (s?: string): Record<string, unknown> => {
    if (!s) return {};
    try {
      return JSON.parse(s) as Record<string, unknown>;
    } catch {
      return { raw: s };
    }
  };

  const audits: Audit[] = rawAuditLogs.items.map((a, i) => ({
    id: i + 1,
    rawId: a.id,
    event: a.actionType,
    schema: a.entityName,
    user: a.username ?? "system",
    ip: a.ipAddress ?? "127.0.0.1",
    time: a.occurredAtUtc.replace("T", " ").slice(0, 19),
    old: parseJsonObj(a.oldValuesJson),
    next: parseJsonObj(a.newValuesJson),
  }));

  const logins: Audit[] = rawLoginLogs.items.map((l, i) => ({
    id: i + 1,
    rawId: l.id,
    event: l.succeeded
      ? "تسجيل دخول ناجح"
      : l.failureReason?.includes("5") || l.failureReason?.includes("قفل")
        ? "قفل بعد 5 محاولات"
        : "محاولة دخول غير ناجحة",
    schema: "audit.LoginLogs",
    user: l.usernameAttempted || l.username || "—",
    ip: l.ipAddress ?? "127.0.0.1",
    time: l.occurredAtUtc.replace("T", " ").slice(0, 19),
    old: {},
    next: { succeeded: l.succeeded, reason: l.failureReason ?? "—" },
  }));

  const approvals = rawApprovals.map((c, i) => ({
    id: i + 1,
    rawId: c.id,
    title: c.targetEntityName || c.justificationAr,
    maker: c.requestedByNameAr ?? "مسؤول",
    makerUserId: c.requestedByUserId,
    date: (c.requestedAtUtc ?? new Date().toISOString()).slice(0, 10),
    status: c.status === 1 ? "بانتظار الاعتماد" : c.status === 2 ? "معتمد" : "مرفوض",
    reason: c.reviewNotesAr || c.justificationAr,
  }));

  const delegations: Delegation[] = rawDelegations.map((d, i) => ({
    id: i + 1,
    rawId: d.id,
    delegatorUserId: d.delegatorUserId,
    delegateUserId: d.delegateUserId,
    departmentId: d.departmentId,
    from: d.delegatorNameAr,
    to: d.delegateNameAr,
    department: d.departmentNameAr,
    start: d.startDateUtc.slice(0, 10),
    end: d.endDateUtc.slice(0, 10),
    status: d.isCancelled
      ? "ملغى"
      : new Date(d.endDateUtc).getTime() < Date.now()
        ? "منتهي"
        : "نشط",
    includesSigningAuthority: d.includesSigningAuthority,
    includesRoutingReply: d.includesRoutingReply ?? true,
    reasonAr: d.reasonAr,
    isCancelled: d.isCancelled,
  }));

  const years: Item[] = rawFiscalYears.map((y, i) => ({
    id: i + 1,
    name: String(y.hijriYear),
    detail: y.isClosed ? "مغلقة — قراءة فقط" : y.isActive ? "نشطة" : "مفتوحة",
    value: String(y.correspondenceCount ?? 0),
  }));

  const holidays: Item[] = rawHolidays.map((h, i) => ({
    id: i + 1,
    rawId: h.id,
    name: h.nameAr,
    detail: h.holidayDateGregorian.slice(0, 10),
    value: "إجازة رسمية",
  }));

  const sla: Item[] = rawSla.map((s, i) => ({
    id: i + 1,
    rawId: s.id,
    name: SLA_PRIORITY_LABELS[s.priority] ?? `أولوية ${s.priority}`,
    detail: "أيام العمل الرسمية",
    value: String(s.targetResponseWorkdays),
    priority: s.priority,
    warningThresholdPercent: s.warningThresholdPercent ?? 75,
    escalationToManagerWorkdays: s.escalationToManagerWorkdays ?? s.targetResponseWorkdays + 1,
    escalationToExecutiveWorkdays: s.escalationToExecutiveWorkdays ?? s.targetResponseWorkdays + 2,
    isActive: s.isActive ?? true,
  }));

  const entities: Item[] = rawEntities.map((e, i) => ({
    id: i + 1,
    rawId: e.id,
    name: e.nameAr,
    detail: e.entityTypeAr,
    value: e.code,
    isActive: e.isActive,
  }));

  const references: Item[] = rawLookups.map((l, i) => ({
    id: i + 1,
    rawId: l.id,
    name: l.nameAr,
    detail: l.category,
    value: l.code,
    displayOrder: "displayOrder" in l ? l.displayOrder : i + 1,
    isActive: "isActive" in l ? l.isActive : true,
  }));

  const backups: Backup[] = (opsSummary?.recentBackups ?? []).map((b, i) => ({
    id: i + 1,
    type: b.backupType,
    time: b.startedAtUtc.replace("T", " ").slice(0, 16),
    size: b.sizeMb && b.sizeMb > 0 ? `${b.sizeMb} MB` : "—",
    status: b.verificationStatus ?? "تم التحقق",
  }));

  const userNumByRawId = new Map(users.map((u) => [u.rawId, u.id]));
  const sessions: Session[] = rawSessions.map((s, i) => ({
    id: i + 1,
    userId: userNumByRawId.get(s.userId) ?? 0,
    device: `${s.clientApp} · ${s.deviceName}`,
    ip: s.ipAddress || "LAN",
    active: true,
  }));

  const roleTemplates: RoleTemplateRef[] = rawRoles.map((r) => ({
    id: r.id,
    roleCode: r.code,
    nameAr: r.nameAr,
    descriptionAr: r.descriptionAr,
    defaultRlsScopeLevel: r.defaultRlsScopeLevel,
    defaultMaxClearance: r.defaultMaxClearance,
    isAdminAppRole: r.isAdminAppRole,
    isSystemBuiltIn: r.isSystemBuiltIn,
    grantedPermissionCodes: r.grantedPermissionCodes ?? [],
  }));

  const permissionDefs: PermissionDefRef[] = rawPerms.map((p) => ({
    id: p.id,
    permissionCode: p.code,
    tab: p.tab,
    action: p.action,
    titleAr: p.nameAr,
  }));

  const numberingSetting = rawSettings.find((s) => s.key.includes("NumberingMode"));
  const scopedNotifSetting = rawSettings.find(
    (s) => s.key === "Workflow:EnableScopedManagerNotifications",
  );

  const activeHijriYearVal =
    rawFiscalYears.find((y) => y.isActive && !y.isClosed)?.hijriYear ??
    rawFiscalYears[0]?.hijriYear;
  const matchedHijriRule =
    (activeHijriYearVal
      ? rawHijriRules.find((r) => r.hijriYear === activeHijriYearVal)
      : undefined) ?? rawHijriRules[0];

  return {
    data: {
      ...base,
      departments,
      sections,
      employees,
      users,
      sessions,
      audits,
      logins,
      approvals,
      delegations,
      backups,
      holidays,
      sla,
      entities,
      references,
      years,
      offset: matchedHijriRule?.offsetDays ?? 0,
      numbering:
        numberingSetting?.value === "Unified" ? "تسلسل موحّد" : "ترقيم مستقل حسب الاتجاه والسرية",
      enableScopedManagerNotifications: scopedNotifSetting?.value?.toLowerCase() !== "false",
      roleTemplates,
      permissionDefs,
      loginStats: rawLoginStats,
      branding: rawBranding,
      letterTemplates: rawLetterTemplates,
      labelTemplates: rawLabelTemplates,
      reportConfigs: rawReportConfigs,
      stamps: rawStamps,
      signatureProfiles: rawSignatureProfiles,
    },
    ops: opsSummary,
    healthy: healthCheck,
  };
}
