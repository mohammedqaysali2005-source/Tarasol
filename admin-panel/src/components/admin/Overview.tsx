import { useEffect, useState } from "react";
import { Link } from "@tanstack/react-router";
import {
  AreaChart,
  Area,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  ResponsiveContainer,
  PieChart,
  Pie,
  Cell,
} from "recharts";
import {
  ShieldCheck,
  Activity,
  Database,
  HardDrive,
  UsersRound,
  ArrowUpLeft,
  RefreshCw,
  CircleCheck,
  LockKeyhole,
  UserCheck,
  ArrowLeft,
  Download,
  FileCheck2,
  Sparkles,
  CheckCircle2,
  X,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { fetchOpsLoginActivity } from "../../api/adminSync";
import { Button, Card, CardTitle, Badge, PageHead, useFilters } from "./ui";
import { AuditInspector } from "./audit-tools";
import type { Audit, DailyLoginStat } from "../../lib/governance";

const SCHEMA_COLORS = [
  "var(--chart-1)",
  "var(--chart-3)",
  "var(--chart-2)",
  "var(--gold-light)",
  "var(--sidebar-muted)",
  "var(--border)",
];

export function Overview() {
  const { data, ops, healthy, currentUser, refreshData, executeApi, notify } = useAdmin();
  const { range, set } = useFilters();
  const [inspect, setInspect] = useState<Audit | null>(null);
  const [hideChecklist, setHideChecklist] = useState(false);

  const showOnboarding =
    !hideChecklist &&
    (data.departments.length <= 1 ||
      data.entities.length === 0 ||
      data.users.length <= 1 ||
      data.roleTemplates.length <= 1);

  const sessions = ops?.activeSessions ?? data.sessions.filter((s) => s.active).length;
  const period: 7 | 30 = range === "30" ? 30 : 7;
  const [liveLoginStats, setLiveLoginStats] = useState<DailyLoginStat[] | null>(null);

  useEffect(() => {
    let active = true;
    void fetchOpsLoginActivity(period).then((rows) => {
      if (active && rows.length > 0) {
        setLiveLoginStats(rows);
      }
    });
    return () => {
      active = false;
    };
  }, [period, data.loginStats]);

  const weekdayLabels = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
  const statsSlice = (liveLoginStats ?? data.loginStats).slice(-period);
  const chartData =
    statsSlice.length > 0
      ? statsSlice.map((st) => {
          const dt = new Date(`${st.dateUtc}T00:00:00Z`);
          return {
            day: period === 7 ? (weekdayLabels[dt.getUTCDay()] ?? st.dateUtc) : st.dateUtc.slice(5),
            success: st.successCount,
            failed: st.failedCount,
            blocked: st.lockedOutCount,
          };
        })
      : Array.from({ length: period }, (_, idx) => {
          const dt = new Date(Date.now() - (period - 1 - idx) * 86400000);
          const iso = dt.toISOString().slice(0, 10);
          const dayLogins = data.logins.filter((l) => l.time.startsWith(iso));
          return {
            day: period === 7 ? (weekdayLabels[dt.getUTCDay()] ?? iso) : iso.slice(5),
            success: dayLogins.filter((l) => l.event === "تسجيل دخول ناجح").length,
            failed: dayLogins.filter((l) => l.event !== "تسجيل دخول ناجح").length,
            blocked: dayLogins.filter((l) => l.event === "قفل بعد 5 محاولات").length,
          };
        });

  const schemaKeys = ["iam.", "core.", "dms.", "config.", "reports.", "ops."];
  const totalAudits = Math.max(1, data.audits.length);
  const failedLoginsCount = statsSlice.reduce((total, stat) => total + stat.failedCount, 0);
  const schemaData = schemaKeys.map((prefix, idx) => {
    const count = data.audits.filter((a) =>
      a.schema.toLowerCase().startsWith(prefix.slice(0, -1)),
    ).length;
    return {
      name: `${prefix}*`,
      value: data.audits.length === 0 ? 0 : Math.round((count * 100) / totalAudits),
      color: SCHEMA_COLORS[idx]!,
    };
  });

  const latestBackup = ops?.recentBackups?.[0] ?? data.backups[0];
  const diskPercent = ops?.diskUsedPercent ?? 0;

  return (
    <>
      <PageHead
        eyebrow="مركز الحوكمة والمراقبة · SCR-24"
        title="نظرة عامة على النظام"
        description={`مرحبًا ${currentUser?.fullNameAr ?? "مسؤول النظام"}، إليك الحالة التشغيلية المباشرة لخادم تراسل.`}
      >
        <Button
          secondary
          onClick={() => {
            void refreshData().then(() => notify("تم تحديث مؤشرات النظام من الخادم"));
          }}
        >
          <RefreshCw size={14} /> تحديث البيانات
        </Button>
        <Link to="/audit" search={{ tab: "تقرير الحوكمة RPT-28" }} className="btn">
          <Download size={14} /> تقرير الحوكمة
        </Link>
      </PageHead>

      <section className="hero">
        <div className="hero-content">
          <div className="hero-label">
            <ShieldCheck size={15} /> وضع الحوكمة والأمن السيبراني
          </div>
          <h2>
            نظامك <span>{healthy ? "مستقر ومؤمّن" : "يحتاج فحص اتصال"}</span>
          </h2>
          <p>بيئة حوكمة مستقلة — متصل بخادم تراسل المركزي وقاعدة البيانات.</p>
          <div className="hero-stats">
            <div className="hero-stat">
              <UsersRound size={18} />
              <div>
                <strong>{sessions}</strong>
                <small>جلسة نشطة</small>
              </div>
            </div>
            <div className="hero-stat">
              <ShieldCheck size={18} />
              <div>
                <strong>{failedLoginsCount}</strong>
                <small>محاولة فاشلة ({period === 7 ? "٧ أيام" : "٣٠ يومًا"})</small>
              </div>
            </div>
            <div className="hero-stat">
              <HardDrive size={18} />
              <div>
                <strong dir="ltr">
                  {latestBackup
                    ? "startedAtUtc" in latestBackup
                      ? latestBackup.startedAtUtc.slice(11, 16)
                      : latestBackup.time.slice(11, 16)
                    : "جاهز"}
                </strong>
                <small>آخر نسخة موحّدة</small>
              </div>
            </div>
          </div>
          <div className="hero-sla">
            <span>التزام استمرارية الأعمال</span>
            <div className="bar">
              <i />
            </div>
            <span dir="ltr">RPO ≤ 15m · RTO ≤ 2h</span>
            <span>متوافق مع سياسة 3-2-1</span>
          </div>
        </div>
        <div className="hero-ring">
          <svg viewBox="0 0 120 120">
            <circle
              cx="60"
              cy="60"
              r="49"
              fill="none"
              stroke="var(--sidebar-active)"
              strokeWidth="7"
            />
            <circle
              cx="60"
              cy="60"
              r="49"
              fill="none"
              stroke="var(--gold-light)"
              strokeWidth="7"
              strokeDasharray="304 308"
              strokeLinecap="round"
            />
          </svg>
          <div>
            <strong>{healthy ? "متصل" : "متعثر"}</strong>
            <small>توافر النظام</small>
          </div>
          <span>مؤشر حي من /health</span>
        </div>
      </section>

      {showOnboarding && (
        <Card className="spaced">
          <CardTitle
            title="دليل التهيئة السريعة للمؤسسة"
            subtitle="أكمل إعداد منظومتك من الصفر أو استورد القوالب المقترحة لتسريع الانطلاق"
          >
            <div style={{ display: "flex", gap: 8 }}>
              <Button
                secondary
                onClick={() =>
                  void executeApi(
                    () =>
                      apiFetch("/api/admin/governance/install-starter-templates", {
                        method: "POST",
                      }),
                    "تثبيت الأدوار الوظيفية وقوائم التصنيف المقترحة",
                  )
                }
              >
                <Sparkles size={14} /> تثبيت القوالب والأدوار المقترحة
              </Button>
              <button
                className="row-action"
                aria-label="إخفاء الدليل"
                onClick={() => setHideChecklist(true)}
              >
                <X size={14} />
              </button>
            </div>
          </CardTitle>
          <div className="action-grid" style={{ paddingTop: 12 }}>
            <Link to="/organization" className="action-tile">
              <CheckCircle2 size={15} />
              <span>الإدارات والأقسام والموظفون ({data.departments.length})</span>
            </Link>
            <Link to="/permissions" className="action-tile">
              <CheckCircle2 size={15} />
              <span>قوالب الأدوار والصلاحيات ({data.roleTemplates.length})</span>
            </Link>
            <Link to="/users" className="action-tile">
              <CheckCircle2 size={15} />
              <span>حسابات الدخول ({data.users.length})</span>
            </Link>
            <Link to="/config" className="action-tile">
              <CheckCircle2 size={15} />
              <span>الجهات الخارجية والمرجعيات ({data.entities.length})</span>
            </Link>
          </div>
        </Card>
      )}

      <div className="section-heading">
        <h2>صحة النظام والخدمات</h2>
        <div>
          <span className="live-dot" />
          مؤشرات حية من SQL Server <span>·</span>
          <Link to="/operations" className="text-link">
            عرض التفاصيل <ArrowUpLeft size={13} />
          </Link>
        </div>
      </div>

      <div className="metrics-grid">
        <Card tilt className="metric">
          <div className="metric-top">
            <div className="metric-icon">
              <Activity size={19} />
            </div>
            <Badge>{healthy ? "يعمل بكفاءة" : "متوقف"}</Badge>
          </div>
          <h3>بوابة التطبيقات والاتصال</h3>
          <div className="metric-value">
            <strong>{ops?.pendingOutbox ?? 0}</strong>
            <span>رسائل Outbox</span>
          </div>
          <p className="metric-desc">حالة ASP.NET Core 8 + SignalR</p>
          <div className="metric-bottom">
            <span>معدل الإخطار الفوري</span>
            <Activity size={14} />
          </div>
        </Card>

        <Card tilt className="metric">
          <div className="metric-top">
            <div className="metric-icon">
              <Database size={19} />
            </div>
            <Badge>{healthy ? "متصلة" : "تحقق"}</Badge>
          </div>
          <h3>قاعدة بيانات SQL Server</h3>
          <div className="metric-value">
            <strong>٧</strong>
            <span>مخططات نشطة</span>
          </div>
          <p className="metric-desc" dir="ltr">
            SQL Server · RCSI Enabled
          </p>
          <div className="metric-bottom">
            <span dir="ltr">Arabic_100_CI_AS</span>
            <CircleCheck size={14} />
          </div>
        </Card>

        <Card tilt className="metric">
          <div className="metric-top">
            <div className="metric-icon">
              <HardDrive size={19} />
            </div>
            <Badge tone={healthy ? "success" : "danger"}>{healthy ? "سليم" : "يتطلب مراجعة"}</Badge>
          </div>
          <h3>مخزن الملفات المشفّر</h3>
          <div className="metric-value">
            <strong dir="ltr">{diskPercent}</strong>
            <span>% مستخدم</span>
          </div>
          <p className="metric-desc" dir="ltr">
            {ops?.diskFreeGb ?? "—"} GB Free · SHA-256
          </p>
          <div className="progress">
            <i style={{ width: `${Math.min(100, diskPercent)}%` }} />
          </div>
          <div className="metric-bottom">
            <span>تشفير AES-256-GCM</span>
            <LockKeyhole size={13} />
          </div>
        </Card>

        <Card tilt className="metric">
          <div className="metric-top">
            <div className="metric-icon">
              <UsersRound size={19} />
            </div>
            <Badge>نشطة</Badge>
          </div>
          <h3>جلسات المستخدمين</h3>
          <div className="metric-value">
            <strong>{sessions}</strong>
            <span>جلسة متصلة</span>
          </div>
          <p className="metric-desc">
            {data.users.filter((u) => u.isAdminAppAllowed).length} مسؤول ·{" "}
            {Math.max(0, data.users.length - data.users.filter((u) => u.isAdminAppAllowed).length)}{" "}
            موظف
          </p>
          <div className="metric-bottom">
            <span>مراقبة الاتصال الفوري</span>
            <Link to="/users" className="text-link">
              إدارة الجلسات <ArrowUpLeft size={12} />
            </Link>
          </div>
        </Card>
      </div>

      <div className="charts-grid">
        <Card>
          <CardTitle
            title="نشاط النظام ومحاولات الدخول"
            subtitle="مؤشرات الدخول الناجح والمحاولات المرفوضة من audit.LoginLogs"
          >
            <div className="range-pills">
              <button className={period === 7 ? "active" : ""} onClick={() => set("range", "7")}>
                ٧ أيام
              </button>
              <button className={period === 30 ? "active" : ""} onClick={() => set("range", "30")}>
                ٣٠ يومًا
              </button>
            </div>
          </CardTitle>
          <div className="chart">
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={chartData} margin={{ top: 20, left: -20, right: 10, bottom: 0 }}>
                <defs>
                  <linearGradient id="activity-fill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0%" stopColor="var(--primary)" stopOpacity={0.17} />
                    <stop offset="100%" stopColor="var(--primary)" stopOpacity={0} />
                  </linearGradient>
                </defs>
                <CartesianGrid vertical={false} stroke="var(--border)" strokeDasharray="3 5" />
                <XAxis
                  dataKey="day"
                  tick={{ fontSize: 8, fill: "var(--muted-foreground)" }}
                  axisLine={false}
                  tickLine={false}
                  dy={10}
                  interval={period === 7 ? 0 : 6}
                />
                <YAxis
                  tick={{ fontSize: 8, fill: "var(--muted-foreground)" }}
                  axisLine={false}
                  tickLine={false}
                  tickCount={5}
                />
                <Tooltip
                  contentStyle={{
                    background: "var(--card)",
                    border: "1px solid var(--border)",
                    borderRadius: 9,
                    fontSize: 10,
                    direction: "rtl",
                  }}
                />
                <Area
                  isAnimationActive={false}
                  name="دخول ناجح"
                  type="monotone"
                  dataKey="success"
                  stroke="var(--chart-1)"
                  strokeWidth={2.4}
                  fill="url(#activity-fill)"
                />
                <Area
                  isAnimationActive={false}
                  name="محاولات فاشلة"
                  type="monotone"
                  dataKey="failed"
                  stroke="var(--chart-2)"
                  strokeWidth={1.6}
                  fill="transparent"
                />
                <Area
                  isAnimationActive={false}
                  name="محاولات محظورة"
                  type="monotone"
                  dataKey="blocked"
                  stroke="var(--chart-3)"
                  strokeDasharray="4 3"
                  fill="transparent"
                />
              </AreaChart>
            </ResponsiveContainer>
          </div>
          <div className="chart-legend">
            <span>
              <i />
              دخول ناجح
            </span>
            <span>
              <i />
              محاولات فاشلة
            </span>
            <span>
              <i />
              محاولات محظورة
            </span>
          </div>
        </Card>

        <Card>
          <CardTitle title="توزيع أحداث التدقيق" subtitle="حسب مخططات قاعدة البيانات">
            <Badge tone="neutral">سجل مباشر</Badge>
          </CardTitle>
          <div className="donut-wrap">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie
                  isAnimationActive={false}
                  data={schemaData}
                  innerRadius={58}
                  outerRadius={78}
                  paddingAngle={3}
                  dataKey="value"
                  stroke="none"
                >
                  {schemaData.map((d) => (
                    <Cell key={d.name} fill={d.color} />
                  ))}
                </Pie>
                <Tooltip
                  contentStyle={{
                    borderRadius: 8,
                    fontSize: 10,
                    borderColor: "var(--border)",
                  }}
                />
              </PieChart>
            </ResponsiveContainer>
            <div className="donut-center">
              <strong dir="ltr">{data.audits.length}</strong>
              <small>حدث تدقيق</small>
            </div>
          </div>
          <div className="schema-legend">
            {schemaData.map((d) => (
              <div key={d.name}>
                <i style={{ background: d.color }} />
                <span>{d.name}</span>
                <b>{d.value}%</b>
              </div>
            ))}
          </div>
        </Card>
      </div>

      <div className="bottom-grid">
        <Card>
          <CardTitle title="آخر أحداث الحوكمة والأمان" subtitle="سجل لحظي محصّن وغير قابل للتعديل">
            <Badge tone="neutral">
              <LockKeyhole size={10} /> Append-Only
            </Badge>
          </CardTitle>
          <div className="event-list">
            {data.audits.slice(0, 6).map((a, i) => (
              <button className="event-row" key={a.id} onClick={() => setInspect(a)}>
                <div className="event-symbol">
                  {i % 3 === 0 ? (
                    <ShieldCheck size={16} />
                  ) : i % 3 === 1 ? (
                    <UserCheck size={16} />
                  ) : (
                    <FileCheck2 size={16} />
                  )}
                </div>
                <div>
                  <strong>{a.event}</strong>
                  <p>
                    {a.user} · <span dir="ltr">{a.schema}</span>
                  </p>
                </div>
                <span dir="ltr">{a.time.slice(11, 16)}</span>
                <ArrowUpLeft size={13} />
              </button>
            ))}
          </div>
          <div className="card-footer">
            <Link to="/audit" className="text-link">
              عرض سجل التدقيق الكامل <ArrowLeft size={13} />
            </Link>
          </div>
        </Card>

        <Card>
          <CardTitle title="النسخ الاحتياطي الموحّد" subtitle="حماية البيانات وفق استراتيجية 3-2-1">
            <HardDrive size={19} style={{ color: "var(--primary)" }} />
          </CardTitle>
          <div className="backup-brief">
            <div className="backup-status">
              <CircleCheck size={22} />
              <div>
                <strong>حالة النسخ الموحّد والاستعادة</strong>
                <p>قاعدة البيانات + مخزن الملفات المشفّر</p>
              </div>
            </div>
            <div className="backup-data-row">
              <span>إجمالي سجل النسخ</span>
              <b>{data.backups.length} عمليات مسجلة</b>
            </div>
            <div className="backup-data-row">
              <span>حالة آخر نسخة</span>
              <b
                style={{
                  color:
                    data.backups[0]?.status === "Verified"
                      ? "var(--success)"
                      : "var(--muted-foreground)",
                }}
              >
                {data.backups[0]
                  ? data.backups[0].status === "Verified"
                    ? "تم التحقق منها"
                    : data.backups[0].status
                  : "لا توجد نسخ مسجّلة"}
              </b>
            </div>
            <div className="backup-levels">
              <div>
                <strong>٣</strong>
                <p>نسخ من البيانات</p>
              </div>
              <ArrowLeft size={13} />
              <div>
                <strong>٢</strong>
                <p>وسيطا تخزين</p>
              </div>
              <ArrowLeft size={13} />
              <div>
                <strong>١</strong>
                <p>نسخة خارجية معزولة</p>
              </div>
            </div>
            <Link to="/operations" className="btn btn-secondary">
              إدارة النسخ والاستعادة <ArrowUpLeft size={13} />
            </Link>
          </div>
        </Card>
      </div>
      {inspect && <AuditInspector event={inspect} onClose={() => setInspect(null)} />}
    </>
  );
}
