export const roles = [
  "موظف قيد",
  "مراقب تدقيق",
  "مدير إدارة",
  "أمين أرشيف",
  "قيادة عليا",
  "مسؤول نظام IT",
] as const;

export const permissionTabs = [
  "سجل الوارد والصادر",
  "القيد والردود",
  "الإحالات والمتابعة",
  "الأرشيف والصناديق",
  "التقارير والباركود",
  "الدليل والجهات",
] as const;

export const actions = [
  "استعراض",
  "إضافة",
  "تعديل",
  "حذف منطقي",
  "طباعة / تصدير",
  "توقيع إلكتروني",
] as const;

export interface Department {
  id: number;
  rawId?: string;
  code?: string;
  name: string;
  parentDepartmentRawId?: string | null;
  managerEmployeeRawId?: string | null;
}

export interface Section {
  id: number;
  rawId?: string;
  code?: string;
  departmentId: number;
  departmentRawId?: string;
  name: string;
  manager: string;
  headEmployeeRawId?: string | null;
}

export interface Employee {
  id: number;
  rawId?: string;
  employeeNumber?: string;
  name: string;
  jobTitleAr?: string;
  sectionId: number;
  departmentRawId?: string;
  sectionRawId?: string;
  phone?: string | null;
  email?: string | null;
  referrals: number;
  archived: boolean;
  hasUserAccount?: boolean;
}

export interface UserYearAccessRef {
  hijriYear: number;
  canRead: boolean;
  canRegister: boolean;
}

export interface User {
  id: number;
  rawId?: string;
  username: string;
  employeeId: number;
  employeeRawId?: string;
  role: string;
  roleRawId?: string;
  status: string;
  lastLogin: string;
  reset: boolean;
  rls: string;
  rlsLevel?: number;
  clearance: string;
  clearanceLevel?: number;
  years: string[];
  yearAccess?: UserYearAccessRef[];
  folders: string[];
  overrides: Record<string, boolean>;
  isAdminAppAllowed?: boolean;
  excludeFromInboxes?: boolean;
  forensicTraceCode?: string;
  isSigningEnabled?: boolean;
  signingAuthorityLevel?: number;
  certificateSerial?: string | null;
  certificateStatus?: number;
  printedTitleAr?: string | null;
  officialStampId?: string | null;
  hasVisualSignature?: boolean;
  mustChangeSigningPin?: boolean;
}

export interface Session {
  id: number;
  userId: number;
  device: string;
  ip: string;
  active: boolean;
}

export interface Audit {
  id: number;
  rawId?: string;
  event: string;
  schema: string;
  user: string;
  ip: string;
  time: string;
  old: Record<string, unknown>;
  next: Record<string, unknown>;
}

export interface Approval {
  id: number;
  rawId?: string;
  title: string;
  maker: string;
  makerUserId?: string;
  date: string;
  status: string;
  reason: string;
}

export interface Delegation {
  id: number;
  rawId?: string;
  delegatorUserId?: string;
  delegateUserId?: string;
  departmentId?: string;
  from: string;
  to: string;
  department: string;
  start: string;
  end: string;
  status: string;
  includesSigningAuthority?: boolean;
  includesRoutingReply?: boolean;
  reasonAr?: string;
  isCancelled?: boolean;
}

export interface OfficialStampRef {
  id: string;
  code: string;
  nameAr: string;
  departmentId?: string | null;
  departmentNameAr?: string | null;
  isActive: boolean;
  imageUrl: string;
}

export interface AdminSignatureProfileRef {
  userId: string;
  username: string;
  fullNameAr: string;
  departmentNameAr: string;
  isSigningEnabled: boolean;
  signingAuthorityLevel: number;
  printedTitleAr?: string | null;
  officialStampId?: string | null;
  officialStampNameAr?: string | null;
  hasVisualSignature: boolean;
  certificateSerial?: string | null;
  certificateStatus: number;
  mustChangeSigningPin: boolean;
  issuedAtUtc?: string | null;
  expiresAtUtc?: string | null;
  revokedAtUtc?: string | null;
  revocationReasonAr?: string | null;
}

export interface Backup {
  id: number;
  type: string;
  time: string;
  size: string;
  status: string;
}

export interface Item {
  id: number;
  rawId?: string;
  name: string;
  detail: string;
  value: string;
  extra?: string;
  isActive?: boolean;
  priority?: number;
  warningThresholdPercent?: number;
  escalationToManagerWorkdays?: number;
  escalationToExecutiveWorkdays?: number;
  displayOrder?: number;
}

export interface DailyLoginStat {
  dateUtc: string;
  successCount: number;
  failedCount: number;
  lockedOutCount: number;
}

export interface RoleTemplateRef {
  id: string;
  roleCode: string;
  nameAr: string;
  descriptionAr?: string;
  defaultRlsScopeLevel?: number;
  defaultMaxClearance?: number;
  isAdminAppRole?: boolean;
  isSystemBuiltIn?: boolean;
  grantedPermissionCodes?: string[];
}

export interface PermissionDefRef {
  id: string;
  permissionCode: string;
  tab: number;
  action: number;
  titleAr: string;
}

export interface AuthorityBranding {
  countryHeaderLine1: string;
  ministryHeaderLineAr: string;
  authorityNameAr: string;
  authorityShortNameAr: string;
  subUnitHeaderAr: string;
  countryHeaderEn: string;
  ministryHeaderEn: string;
  authorityNameEn: string;
  leftHeaderTemplateAr: string;
  footerAddressLineAr: string;
  footerContactLineAr: string;
  watermarkPatternTemplate: string;
  primaryColorHex: string;
  deepColorHex: string;
  accentGoldHex: string;
  logoHeightMm: number;
  watermarkLogoOpacity: number;
  showWatermarkLogo: boolean;
  showEmblemInLetterhead: boolean;
  showDividerLine: boolean;
  hasCustomLogo: boolean;
  logoMimeType?: string | null;
  logoETag: string;
  logoUrl: string;
}

export interface LetterTemplateRef {
  id: string;
  code: string;
  nameAr: string;
  categoryAr: string;
  bodyTemplate: string;
  footerText?: string | null;
  defaultHeaderLinesJson?: string | null;
  defaultFooterText?: string | null;
  showBarcodeByDefault: boolean;
  requiresOfficialSeal: boolean;
  isActive: boolean;
}

export interface LabelTemplateRef {
  id: string;
  code: string;
  nameAr: string;
  widthMm: number;
  heightMm: number;
  dpi: number;
  zplTemplate: string;
  isDefault: boolean;
  isActive: boolean;
}

export interface ReportColumnConfig {
  key: string;
  labelAr: string;
  visible: boolean;
  order: number;
  widthWeight: number;
}

export interface ReportSignOffBlock {
  titleAr: string;
  subtitleAr?: string | null;
}

export interface DlpWatermarkPolicy {
  watermarkMode: "TraceCodeOnly" | "TraceCodeAndName" | "MinimalFooterForExternalOfficial";
  gridTileOpacity: number;
  watermarkGridDensity: string;
  gridCols: number;
  gridRows: number;
}

export interface ForensicUserSummary {
  userId: string;
  username: string;
  fullNameAr: string;
  employeeNumber: string;
  departmentNameAr: string;
  sectionNameAr?: string | null;
  jobTitleAr: string;
  forensicTraceCode: string;
  isActive: boolean;
  lastLoginAtUtc?: string | null;
}

export interface ForensicPrintLogItem {
  id: string;
  printedAtUtc: string;
  username: string;
  reportCode: string;
  correspondenceId?: string | null;
  outputFormat: string;
  watermarkText: string;
  signatureHmac: string;
}

export interface ForensicAttachmentAccessItem {
  id: string;
  occurredAtUtc: string;
  username: string;
  forensicTraceCode: string;
  attachmentId: string;
  correspondenceId: string;
  actionType: string;
  traceEventCode: string;
  deliveredSha256: string;
  originalSha256: string;
  ipAddress?: string | null;
}

export interface ForensicTraceReport {
  query: string;
  matchedUser?: ForensicUserSummary | null;
  recentPrintLogs: ForensicPrintLogItem[];
  recentAttachmentAccessLogs: ForensicAttachmentAccessItem[];
}

export interface AdminReportConfig {
  id: string;
  reportCode: string;
  groupNameAr: string;
  titleAr: string;
  descriptionAr: string;
  requiredPermissionCode: string;
  supportsPdf: boolean;
  supportsExcel: boolean;
  supportsWord: boolean;
  requiresAdminApp: boolean;
  displayOrder: number;
  isActive: boolean;
  pageOrientation: "Auto" | "Portrait" | "Landscape";
  useAuthorityLetterhead: boolean;
  customSubtitleAr?: string | null;
  columnsConfigJson?: string | null;
  signOffBlocksJson?: string | null;
  allowedRoleCodesJson?: string | null;
  defaultColumns: ReportColumnConfig[];
}

export function createDefaultBranding(): AuthorityBranding {
  return {
    countryHeaderLine1: "منظومة الإدارة الإلكترونية",
    ministryHeaderLineAr: "الجهة الخارجية (أ)",
    authorityNameAr: "نظام تراسل للمراسلات الإدارية",
    authorityShortNameAr: "تراسل",
    subUnitHeaderAr: "",
    countryHeaderEn: "Electronic Administration System",
    ministryHeaderEn: "",
    authorityNameEn: "Tarasol Correspondence Management System",
    leftHeaderTemplateAr:
      "الرقم المرجعي: {{RegistryNumber}}\nالتاريخ الهجري: {{HijriDate}}\nالموافق: {{GregorianDate}}",
    footerAddressLineAr: "وثيقة رسمية صادرة إلكترونياً عبر نظام «تراسل»",
    footerContactLineAr: "",
    watermarkPatternTemplate:
      "{{AuthorityShortName}} | {{Username}} | {{ServerUtc}} | {{RegistryNumber}}",
    primaryColorHex: "#0F4C4C",
    deepColorHex: "#0D3A34",
    accentGoldHex: "#C9A65B",
    logoHeightMm: 29,
    watermarkLogoOpacity: 0.05,
    showWatermarkLogo: true,
    showEmblemInLetterhead: true,
    showDividerLine: true,
    hasCustomLogo: false,
    logoMimeType: "image/png",
    logoETag: "default-official-logo",
    logoUrl: "/api/directory/branding/logo",
  };
}

export interface AdminData {
  departments: Department[];
  sections: Section[];
  employees: Employee[];
  users: User[];
  sessions: Session[];
  audits: Audit[];
  logins: Audit[];
  approvals: Approval[];
  delegations: Delegation[];
  senders: Delegation[];
  backups: Backup[];
  workflows: Item[];
  references: Item[];
  entities: Item[];
  holidays: Item[];
  sla: Item[];
  years: Item[];
  offset: number;
  numbering: string;
  manualLock: boolean;
  enableScopedManagerNotifications?: boolean;
  packages: Item[];
  roleTemplates: RoleTemplateRef[];
  permissionDefs: PermissionDefRef[];
  loginStats: DailyLoginStat[];
  branding: AuthorityBranding;
  letterTemplates: LetterTemplateRef[];
  labelTemplates: LabelTemplateRef[];
  reportConfigs: AdminReportConfig[];
  stamps: OfficialStampRef[];
  signatureProfiles: AdminSignatureProfileRef[];
}

export function createEmptyAdminData(): AdminData {
  return {
    departments: [],
    sections: [],
    employees: [],
    users: [],
    sessions: [],
    audits: [],
    logins: [],
    approvals: [],
    delegations: [],
    senders: [],
    backups: [],
    workflows: [
      {
        id: 1,
        name: "المسار الإداري القياسي",
        detail: "القيد ← مدير الإدارة ← القسم المختص ← الأرشيف",
        value: "5 أيام عمل",
      },
      {
        id: 2,
        name: "مسار المعاملات العاجلة",
        detail: "القيد ← القيادة العليا ← التنفيذ",
        value: "يوم عمل واحد",
      },
    ],
    references: [],
    entities: [],
    holidays: [],
    sla: [],
    years: [],
    offset: 0,
    numbering: "تسلسل موحّد",
    manualLock: true,
    enableScopedManagerNotifications: true,
    packages: [
      {
        id: 1,
        name: "Tarasol.Desktop.Wpf",
        detail: "محطات الموظفين · MSIX + GPO",
        value: "2.0.0",
      },
      {
        id: 2,
        name: "Tarasol.AdminPortal",
        detail: "بوابة تقنية المعلومات المستقلة",
        value: "2.0.0",
      },
    ],
    roleTemplates: [],
    permissionDefs: [],
    loginStats: [],
    branding: createDefaultBranding(),
    letterTemplates: [],
    labelTemplates: [],
    reportConfigs: [],
    stamps: [],
    signatureProfiles: [],
  };
}

export function canChangeAdmin(users: User[], id: number, status: string, role: string): boolean {
  const u = users.find((x) => x.id === id);
  return !(
    u?.role === "مسؤول نظام IT" &&
    u.status === "نشط" &&
    (status !== "نشط" || role !== "مسؤول نظام IT") &&
    users.filter((x) => x.role === "مسؤول نظام IT" && x.status === "نشط").length <= 1
  );
}

export function canArchiveEmployee(
  data: Pick<AdminData, "users" | "employees">,
  id: number,
): boolean {
  return (
    !data.users.some((u) => u.employeeId === id && u.status !== "مجمّد") &&
    !data.employees.find((e) => e.id === id)?.referrals
  );
}

export function clampOffset(n: number): number {
  return Math.max(-2, Math.min(2, n));
}

export function loginValid(username: string, password: string): boolean {
  return username.trim().length > 0 && password.length >= 6;
}

export function lockAfter(attempts: number): boolean {
  return attempts >= 5;
}

export function canApprove(
  maker: string,
  reason: string,
  currentAdminName = "مسؤول نظام تقنية المعلومات",
): boolean {
  return maker.trim() !== currentAdminName.trim() && reason.trim().length > 0;
}

export function isWorkday(day: number): boolean {
  return day === 6 || (day >= 0 && day <= 3);
}

export function rolePermission(role: string, tab: number, action: number): boolean {
  if (action === 5) {
    return (
      tab === 1 && (role === "مسؤول نظام IT" || role === "قيادة عليا" || role === "مدير إدارة")
    );
  }
  return (
    role === "مسؤول نظام IT" ||
    role === "قيادة عليا" ||
    action === 0 ||
    (role === "مدير إدارة" && action !== 3) ||
    (role === "مراقب تدقيق" && (action === 0 || action === 4)) ||
    (role === "أمين أرشيف" && (tab === 3 || (tab === 4 && action === 4))) ||
    (role === "موظف قيد" &&
      ((tab < 2 && (action === 1 || action === 2)) || (tab === 4 && action === 4)))
  );
}

export const PASSWORD_MIN_LENGTH = 6;
export const PASSWORD_POLICY_MESSAGE = "يجب أن لا تقل كلمة المرور عن 6 خانات.";

export function evaluatePasswordStrength(pw: string): boolean {
  return pw.trim().length > 0 && pw.length >= PASSWORD_MIN_LENGTH;
}
