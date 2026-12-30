import { useState } from "react";
import { TransformWrapper, TransformComponent, useControls } from "react-zoom-pan-pinch";
import {
  Server,
  Database,
  HardDrive,
  Cloud,
  ShieldCheck,
  Play,
  RotateCcw,
  Download,
  CheckCircle2,
  LoaderCircle,
  Monitor,
  Plus,
  Minus,
  Maximize,
  Activity,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import {
  Button,
  Card,
  CardTitle,
  PageHead,
  FilterBar,
  Badge,
  useFilters,
  Pagination,
  Empty,
  downloadCsv,
} from "./ui";

export function Operations() {
  const { data, branding, ops, healthy, refreshData, executeApi, notify } = useAdmin();
  const { q, filter, page } = useFilters();
  const [running, setRunning] = useState(false);

  const backups = data.backups.filter(
    (b) =>
      (b.type + b.time + b.status).toLowerCase().includes(q.toLowerCase()) &&
      (!filter || b.type === filter),
  );

  const triggerSla = async () => {
    setRunning(true);
    try {
      await executeApi(
        () => apiFetch("/api/ops/jobs/sla-run", { method: "POST" }),
        "تنفيذ فحص مهل SLA والتصعيد الدوري",
      );
    } finally {
      setRunning(false);
    }
  };

  const triggerBackup = async () => {
    setRunning(true);
    try {
      await executeApi(
        () => apiFetch("/api/ops/backups/run", { method: "POST" }),
        "تشغيل النسخة الاحتياطية الموحدة 3-2-1",
      );
    } finally {
      setRunning(false);
    }
  };

  return (
    <>
      <PageHead
        eyebrow="استمرارية الأعمال والمراقبة · SCR-32"
        title="الخادم والنسخ الاحتياطي"
        description="مراقبة /health الحية، مؤشرات القرص، تشغيل التصعيد الدوري، وسجل النسخ الاحتياطي الموحد 3-2-1."
      >
        <Button secondary disabled={running} onClick={() => void triggerSla()}>
          <RotateCcw size={14} /> تشغيل دورة SLA الآن
        </Button>
        <Button disabled={running} onClick={() => void triggerBackup()}>
          {running ? <LoaderCircle size={15} className="spin" /> : <Play size={14} />} تشغيل نسخة
          موحّدة فورية
        </Button>
      </PageHead>

      <div className="summary-grid">
        <Card tilt className="summary-card">
          <div>
            <p>حالة الخادم /health</p>
            <strong>{healthy ? "سليم ✓" : "تحقق"}</strong>
          </div>
          <Activity size={27} />
        </Card>
        <Card tilt className="summary-card">
          <div>
            <p>مساحة FileVault المستخدمة</p>
            <strong dir="ltr">
              {ops?.diskUsedPercent ?? 0}
              <small>%</small>
            </strong>
          </div>
          <HardDrive size={27} />
        </Card>
        <Card tilt className="summary-card">
          <div>
            <p>إشعارات قيد الإرسال</p>
            <strong>{ops?.pendingOutbox ?? 0}</strong>
          </div>
          <ShieldCheck size={27} />
        </Card>
      </div>

      <Card>
        <CardTitle
          title="بنية النظام والنسخ الموحّد 3-2-1"
          subtitle={`البنية الإنتاجية الحية في ${branding.authorityNameAr}`}
        >
          <Badge>{healthy ? "جميع العقد متصلة" : "في انتظار الفحص"}</Badge>
        </CardTitle>
        <TransformWrapper
          minScale={0.65}
          maxScale={2.5}
          initialScale={1}
          centerOnInit
          wheel={{ step: 0.035 }}
          doubleClick={{ disabled: true }}
        >
          <div className="topology-controls">
            <Button
              secondary
              onClick={() =>
                void refreshData().then(() => notify("تم التحقق الفوري من حالة اتصال كافة الخدمات"))
              }
            >
              <ShieldCheck size={13} /> فحص الاتصال الآن
            </Button>
          </div>
          <TopologyCanvas />
        </TransformWrapper>
        <div className="topology-caption">
          <span>
            <i /> اتصال مشفّر
          </span>
          <span>٣ نسخ · وسيطان · نسخة خارجية معزولة</span>
          <span dir="ltr">RPO ≤ 15m · RTO ≤ 2h</span>
        </div>
      </Card>

      <div className="schedule-grid spaced">
        {[
          {
            type: "FULL",
            icon: Database,
            time: "يوميًا · 02:00",
            detail: "احتفاظ 30 يومًا + شهري 12 شهرًا",
            verify: "RESTORE VERIFYONLY",
          },
          {
            type: "Differential",
            icon: HardDrive,
            time: "08:00 / 14:00 / 20:00",
            detail: "كل 6 ساعات · على وحدة NAS معزولة",
            verify: "SHA-256 Verified",
          },
          {
            type: "Transaction Log",
            icon: Server,
            time: "كل 15 دقيقة",
            detail: "RPO ≤ 15 دقيقة · RTO ≤ ساعتين",
            verify: "سلسلة سجل متصلة",
          },
          {
            type: "Off-site AES-256",
            icon: Cloud,
            time: "أسبوعيًا · نهاية الأربعاء",
            detail: "قبل عطلة الخميس والجمعة · Air-Gapped",
            verify: "نسخة خارجية موثقة",
          },
        ].map((s) => (
          <Card className="schedule-card" key={s.type}>
            <div className="metric-icon">
              <s.icon size={21} />
            </div>
            <h3 dir="ltr">{s.type}</h3>
            <strong>{s.time}</strong>
            <p>{s.detail}</p>
            <Badge>
              <CheckCircle2 size={11} />
              {s.verify}
            </Badge>
          </Card>
        ))}
      </div>

      <Card className="spaced">
        <CardTitle
          title="سجل النسخ الاحتياطي والتحقق"
          subtitle="سجل ops.BackupJobLogs من SQL Server"
        >
          <Button
            secondary
            onClick={() =>
              downloadCsv(
                backups.map((b) => ({
                  نوع_النسخة: b.type,
                  التوقيت: b.time,
                  الحجم: b.size,
                  الحالة: b.status,
                })),
                "tarassul-backups.csv",
              )
            }
          >
            <Download size={14} /> تصدير CSV
          </Button>
        </CardTitle>
        <FilterBar
          placeholder="البحث في سجل النسخ..."
          options={["FULL", "Differential", "Log", "Off-site"]}
        />
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>نوع النسخة</th>
                <th>وقت التنفيذ المركزي UTC</th>
                <th>الحجم</th>
                <th>حالة التحقق</th>
              </tr>
            </thead>
            <tbody>
              {backups.slice((page - 1) * 7, page * 7).map((b) => (
                <tr key={b.id}>
                  <td>
                    <strong dir="ltr">{b.type}</strong>
                  </td>
                  <td dir="ltr">{b.time}</td>
                  <td dir="ltr">{b.size}</td>
                  <td>
                    <Badge>{b.status}</Badge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {!backups.length && <Empty />}
        <Pagination count={backups.length} />
      </Card>

      <div className="section-heading">
        <h2>التوزيع المركزي للحزم · MSIX / GPO</h2>
        <Badge tone="neutral">توزيع مستقل لمحطات العمل</Badge>
      </div>
      <div className="two-column">
        {data.packages.map((p) => (
          <Card className="package-card" key={p.id}>
            <div>
              <div className="metric-icon">
                <Monitor size={24} />
              </div>
              <Badge tone="success">حزمة موقعة معتمدة</Badge>
            </div>
            <h3 dir="ltr">{p.name}</h3>
            <p>{p.detail}</p>
            <div className="package-version">
              <span>الإصدار المعتمد</span>
              <strong dir="ltr">{p.value}</strong>
              <Badge tone="neutral">.appinstaller</Badge>
            </div>
          </Card>
        ))}
      </div>
    </>
  );
}

function TopologyCanvas() {
  const { zoomIn, zoomOut, resetTransform } = useControls();
  return (
    <>
      <div className="zoom-controls">
        <button aria-label="تكبير مخطط النظام" onClick={() => zoomIn()}>
          <Plus size={16} />
        </button>
        <button aria-label="تصغير مخطط النظام" onClick={() => zoomOut()}>
          <Minus size={16} />
        </button>
        <button aria-label="إعادة ضبط مخطط النظام" onClick={() => resetTransform()}>
          <Maximize size={16} />
        </button>
      </div>
      <TransformComponent wrapperClass="topology-viewport" contentClass="topology-content">
        <div className="topology-diagram">
          <svg viewBox="0 0 850 220" className="topology-lines" aria-hidden="true">
            <defs>
              <linearGradient id="connection-line">
                <stop stopColor="var(--primary)" />
                <stop offset="1" stopColor="var(--gold-bright)" />
              </linearGradient>
            </defs>
            <path
              d="M105 110H745"
              stroke="url(#connection-line)"
              strokeWidth="2"
              strokeDasharray="5 5"
              fill="none"
              className="data-pulse"
            />
          </svg>
          {[
            {
              icon: Server,
              title: "خادم التطبيقات",
              detail: "ASP.NET Core 8",
              tag: "API + SignalR",
            },
            {
              icon: Database,
              title: "قاعدة البيانات",
              detail: "SQL Server RCSI",
              tag: "7 Schemas",
            },
            {
              icon: HardDrive,
              title: "مخزن الملفات",
              detail: "AES-256 / SHA-256",
              tag: "FileVault",
            },
            {
              icon: ShieldCheck,
              title: "وحدة NAS المعزولة",
              detail: "Encrypted Storage",
              tag: "نسخة محلية",
            },
            {
              icon: Cloud,
              title: "النسخة الخارجية",
              detail: "Air-Gapped Off-site",
              tag: "نسخة معزولة",
            },
          ].map((n, i) => (
            <div className="topology-node" key={n.title}>
              <div className={`topology-node-icon node-${i}`}>
                <n.icon size={32} />
                <i />
              </div>
              <strong>{n.title}</strong>
              <span dir="ltr">{n.detail}</span>
              <small>{n.tag}</small>
            </div>
          ))}
        </div>
      </TransformComponent>
    </>
  );
}
