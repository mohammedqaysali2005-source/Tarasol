import { useState } from "react";
import {
  Download,
  LockKeyhole,
  ArrowUpLeft,
  ShieldCheck,
  FileSpreadsheet,
  Search,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { fetchForensicTrace } from "../../api/adminSync";
import type { Audit, ForensicTraceReport } from "../../lib/governance";
import {
  Button,
  Card,
  PageHead,
  FilterBar,
  Field,
  Badge,
  Tabs,
  useFilters,
  Pagination,
  Empty,
  downloadCsv,
  DualDate,
} from "./ui";
import { AuditInspector } from "./audit-tools";
import { Emblem } from "../brand/Emblem";

export function AuditPage() {
  const { data, downloadRpt28, downloadReport } = useAdmin();
  const { q, filter, page, tab } = useFilters();
  const [inspect, setInspect] = useState<Audit | null>(null);

  const tabs = [
    "سجل التدقيق",
    "الدخول والأحداث الأمنية",
    "تقرير الحوكمة RPT-28",
    "تقصّي رمز التسريب",
  ];
  const active = tabs.includes(tab) ? tab : tabs[0];
  const logs = active === tabs[1] ? data.logins : data.audits;
  const filtered = logs.filter(
    (a) =>
      (a.event + a.schema + a.user + a.ip + a.time).toLowerCase().includes(q.toLowerCase()) &&
      (!filter || a.schema === filter || a.event === filter),
  );
  const shown = filtered.slice(
    (Math.min(page, Math.max(1, Math.ceil(filtered.length / 7))) - 1) * 7,
    Math.min(page, Math.max(1, Math.ceil(filtered.length / 7))) * 7,
  );

  const csv = () =>
    downloadCsv(
      filtered.map((a) => ({
        الحدث: a.event,
        الجدول: a.schema,
        المستخدم: a.user,
        العنوان: a.ip,
        التوقيت: a.time,
        القيم_السابقة: a.old,
        القيم_الجديدة: a.next,
      })),
      "tarassul-audit-logs.csv",
    );

  return (
    <>
      <PageHead
        eyebrow="التدقيق المؤسسي المحصّن · SCR-31"
        title="سجل التدقيق والدخول"
        description="أثر رقمي تراكمي غير قابل للتعديل مع توليد تقرير الحوكمة الرسمي RPT-28 من الخادم."
      >
        <Button secondary onClick={csv}>
          <Download size={14} /> تصدير CSV
        </Button>
        {active === tabs[2] && (
          <>
            <Button secondary onClick={() => void downloadReport("RPT-26", 1)}>
              <Download size={14} /> تقرير تدقيق المعاملات RPT-26
            </Button>
            <Button secondary onClick={() => void downloadReport("RPT-15", 1)}>
              <Download size={14} /> مؤشرات أداء الإدارات RPT-15
            </Button>
            <Button secondary onClick={() => void downloadRpt28(2)}>
              <FileSpreadsheet size={14} /> تصدير RPT-28 Excel
            </Button>
            <Button onClick={() => void downloadRpt28(1)}>
              <Download size={14} /> تنزيل RPT-28 PDF الرسمي
            </Button>
          </>
        )}
      </PageHead>

      <div className="audit-banner">
        <LockKeyhole size={24} />
        <div>
          <strong>سجل تدقيق محصّن بنمط Append-Only</strong>
          <p>مُفعّل DENY UPDATE / DENY DELETE على مستوى محرك SQL Server والزنادات التراكمية</p>
        </div>
        <Badge tone="warning">غير قابل للتعديل</Badge>
      </div>

      <Card>
        <Tabs items={tabs} />
        {active === tabs[2] ? (
          <GovernanceReport />
        ) : active === tabs[3] ? (
          <ForensicLookupPanel />
        ) : (
          <>
            <FilterBar
              placeholder="البحث بالحدث أو المستخدم أو IP..."
              options={
                active === tabs[1]
                  ? ["تسجيل دخول ناجح", "محاولة دخول غير ناجحة", "قفل بعد 5 محاولات"]
                  : Array.from(new Set(data.audits.map((a) => a.schema))).filter(Boolean)
              }
            />
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>الحدث</th>
                    <th>المخطط / الجدول</th>
                    <th>المستخدم</th>
                    <th>عنوان IP</th>
                    <th>توقيت الخادم</th>
                    <th>التفاصيل</th>
                  </tr>
                </thead>
                <tbody>
                  {shown.map((a) => (
                    <tr key={a.id}>
                      <td>
                        <div className="audit-event">
                          <span className="event-symbol">
                            <ShieldCheck size={15} />
                          </span>
                          <strong>{a.event}</strong>
                        </div>
                      </td>
                      <td>
                        <code dir="ltr">{a.schema}</code>
                      </td>
                      <td>{a.user}</td>
                      <td dir="ltr">{a.ip}</td>
                      <td>
                        <DualDate value={a.time} />
                      </td>
                      <td>
                        <button
                          className="row-action"
                          aria-label={`فحص الحدث ${a.id}`}
                          onClick={() => setInspect(a)}
                        >
                          فحص <ArrowUpLeft size={13} />
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {!shown.length && <Empty />}
            <Pagination count={filtered.length} />
          </>
        )}
      </Card>
      {inspect && <AuditInspector event={inspect} onClose={() => setInspect(null)} />}
    </>
  );
}

export function GovernanceReport() {
  const { data, branding, currentUser, serverHijriDate, downloadRpt28 } = useAdmin();

  return (
    <div className="report-container">
      <article className="governance-report" id="governance-report">
        <div className="report-watermark">سري / مقيد بإدارة تقنية المعلومات</div>
        <header className="report-letterhead">
          <div>
            <strong>{branding.countryHeaderLine1}</strong>
            <h2>{branding.authorityNameAr}</h2>
            <p>{branding.subUnitHeaderAr || "إدارة تقنية المعلومات"}</p>
          </div>
          <Emblem size={85} variant="plain" />
          <div>
            <span>رقم التقرير: RPT-28</span>
            <span>التاريخ الهجري: {serverHijriDate} هـ</span>
            <span>بواسطة: {currentUser?.fullNameAr ?? "مسؤول النظام"}</span>
          </div>
        </header>
        <div className="report-title">
          <h1>تقرير الحوكمة الشامل لنظام تراسل</h1>
          <p>ملخص الصلاحيات الهجينة والأحداث الأمنية واستمرارية الأعمال</p>
          <span>سري — مقيد بإدارة تقنية المعلومات (مخرج معتمد عبر QuestPDF / ClosedXML)</span>
        </div>
        <section>
          <h2>أولًا: ملخص الحالة العامة</h2>
          <p>
            بيانات حية مستخلصة من قاعدة البيانات المركزية لنظام تراسل وفق ضوابط العزل الثلاثي وحماية
            الأثر التدقيقي وتكامل مخزن الملفات المشفّر.
          </p>
          <div className="report-stat-row">
            <div>
              <strong>{data.users.length}</strong>
              <span>حسابات المستخدمين</span>
            </div>
            <div>
              <strong>{data.sessions.filter((s) => s.active).length}</strong>
              <span>جلسات نشطة</span>
            </div>
            <div>
              <strong>{data.audits.length}</strong>
              <span>أحداث التدقيق</span>
            </div>
            <div>
              <strong>{data.logins.length}</strong>
              <span>سجلات الدخول</span>
            </div>
          </div>
        </section>
        <section>
          <h2>ثانيًا: ملخص الأدوار الوظيفية</h2>
          <table>
            <thead>
              <tr>
                <th>قالب الدور</th>
                <th>عدد الحسابات</th>
                <th>نطاق الوصول</th>
                <th>الرقابة</th>
              </tr>
            </thead>
            <tbody>
              {[
                "مسؤول نظام IT",
                "قيادة عليا",
                "مدير إدارة",
                "أمين أرشيف",
                "مراقب تدقيق",
                "موظف قيد",
              ].map((r) => (
                <tr key={r}>
                  <td>{r}</td>
                  <td>{data.users.filter((u) => u.role === r).length}</td>
                  <td>
                    {r === "مسؤول نظام IT"
                      ? "بوابة الحوكمة فقط"
                      : "تطبيق الموظفين وفق RLS والتخصيص"}
                  </td>
                  <td>سجل تراكمي محصّن</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
        <footer>نظام تراسل — RPT-28 · تصدير رسمي من الخادم لإدارة تقنية المعلومات</footer>
      </article>
      <div style={{ display: "flex", gap: 10, justifyContent: "center", marginTop: 14 }}>
        <Button onClick={() => void downloadRpt28(1)}>
          <Download size={14} /> تحميل النسخة الرسمية PDF الموقعة
        </Button>
        <Button secondary onClick={() => void downloadRpt28(2)}>
          <FileSpreadsheet size={14} /> تصدير البيانات إلى Excel (.xlsx)
        </Button>
      </div>
    </div>
  );
}

function ForensicLookupPanel() {
  const [query, setQuery] = useState("");
  const [loading, setLoading] = useState(false);
  const [result, setResult] = useState<ForensicTraceReport | null>(null);
  const [err, setErr] = useState("");

  const handleSearch = async (e: React.FormEvent) => {
    e.preventDefault();
    const code = query.trim();
    if (!code) return;
    setLoading(true);
    setErr("");
    try {
      const data = await fetchForensicTrace(code);
      setResult(data);
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : "تعذر تنفيذ استعلام التقصي الجنائي.");
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="stack" style={{ paddingBlock: 12 }}>
      <form
        onSubmit={(ev) => void handleSearch(ev)}
        style={{ display: "flex", gap: 10, alignItems: "flex-end", flexWrap: "wrap" }}
      >
        <div style={{ flex: 1, minWidth: 280 }}>
          <Field label="رمز البصمة الجنائية أو معرّف الحادثة">
            <input
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="أدخل الرقم أو الرمز الظاهر في الصورة أو الورقة المسرّبة (مثل TR-4K8M-7 أو ACC-... أو رمز التحقق)..."
            />
          </Field>
        </div>
        <Button type="submit" disabled={loading || !query.trim()}>
          <Search size={14} /> {loading ? "جاري التقصّي..." : "تقصّي المصدر فوراً"}
        </Button>
      </form>

      {err && <Badge tone="danger">{err}</Badge>}

      {result && (
        <div className="stack">
          {result.matchedUser ? (
            <div
              style={{
                border: "1px solid var(--primary, #114b43)",
                background: "var(--forest-tint, #f2f7f5)",
                borderRadius: 10,
                padding: 14,
              }}
            >
              <div
                style={{
                  display: "flex",
                  justifyContent: "space-between",
                  flexWrap: "wrap",
                  gap: 8,
                }}
              >
                <div>
                  <strong style={{ fontSize: 16 }}>{result.matchedUser.fullNameAr}</strong>
                  <p style={{ margin: "2px 0", opacity: 0.85 }}>
                    {result.matchedUser.jobTitleAr} · {result.matchedUser.departmentNameAr}
                    {result.matchedUser.sectionNameAr
                      ? ` / ${result.matchedUser.sectionNameAr}`
                      : ""}
                  </p>
                  <small dir="ltr">
                    User: {result.matchedUser.username} · Emp#: {result.matchedUser.employeeNumber}
                  </small>
                </div>
                <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
                  <Badge tone="warning">
                    <span dir="ltr">Trace: {result.matchedUser.forensicTraceCode}</span>
                  </Badge>
                  <Badge tone={result.matchedUser.isActive ? "success" : "danger"}>
                    {result.matchedUser.isActive ? "حساب نشط" : "حساب معطل"}
                  </Badge>
                </div>
              </div>
            </div>
          ) : (
            <Empty />
          )}

          {result.recentAttachmentAccessLogs.length > 0 && (
            <div>
              <h3 style={{ marginBlock: "10px 6px" }}>
                سجل الوصول للمرفقات والوسم الجنائي ({result.recentAttachmentAccessLogs.length})
              </h3>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>رمز الحادثة</th>
                      <th>الرمز الجنائي</th>
                      <th>المستخدم</th>
                      <th>الإجراء</th>
                      <th>بصمة النسخة المسلّمة</th>
                      <th>عنوان IP</th>
                      <th>التوقيت</th>
                    </tr>
                  </thead>
                  <tbody>
                    {result.recentAttachmentAccessLogs.map((log) => (
                      <tr key={log.id}>
                        <td dir="ltr">
                          <code>{log.traceEventCode}</code>
                        </td>
                        <td dir="ltr">
                          <code>{log.forensicTraceCode}</code>
                        </td>
                        <td>{log.username}</td>
                        <td>{log.actionType}</td>
                        <td dir="ltr">
                          <code>{log.deliveredSha256.slice(0, 16)}...</code>
                        </td>
                        <td dir="ltr">{log.ipAddress || "—"}</td>
                        <td>
                          <DualDate value={log.occurredAtUtc} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {result.recentPrintLogs.length > 0 && (
            <div>
              <h3 style={{ marginBlock: "10px 6px" }}>
                سجل طباعة وتصدير التقارير والخطابات ({result.recentPrintLogs.length})
              </h3>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>التقرير</th>
                      <th>الصيغة</th>
                      <th>المستخدم</th>
                      <th>رمز التحقق</th>
                      <th>النص الجنائي</th>
                      <th>التوقيت</th>
                    </tr>
                  </thead>
                  <tbody>
                    {result.recentPrintLogs.map((p) => (
                      <tr key={p.id}>
                        <td>{p.reportCode}</td>
                        <td>{p.outputFormat}</td>
                        <td>{p.username}</td>
                        <td dir="ltr">
                          <code>{p.signatureHmac}</code>
                        </td>
                        <td>
                          <small>{p.watermarkText}</small>
                        </td>
                        <td>
                          <DualDate value={p.printedAtUtc} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
