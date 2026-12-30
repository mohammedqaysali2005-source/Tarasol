import { useState } from "react";
import {
  Plus,
  Minus,
  CalendarDays,
  LockKeyhole,
  Hash,
  ShieldCheck,
  ChevronRight,
  ChevronLeft,
  Trash2,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { clampOffset, isWorkday } from "../../lib/governance";
import { Button, Card, CardTitle, PageHead, Field, Modal, Badge } from "./ui";

export function Calendar() {
  const { data, executeApi, serverHijriDate, notify } = useAdmin();
  const [holiday, setHoliday] = useState(false);
  const [name, setName] = useState("");
  const [date, setDate] = useState("2026-12-12");
  const [month, setMonth] = useState(11);
  const [year, setYear] = useState(2026);
  const [hijriMonthRule, setHijriMonthRule] = useState(1);
  const [openYearModal, setOpenYearModal] = useState(false);
  const [newHijriYear, setNewHijriYear] = useState(1449);
  const [newYearStartDate, setNewYearStartDate] = useState("2027-06-06");
  const [newYearSetActive, setNewYearSetActive] = useState(true);
  const [detail, setDetail] = useState("");

  const currentDate = new Date(Date.UTC(year, month, 1));
  const count = new Date(Date.UTC(year, month + 1, 0)).getUTCDate();
  const leading = (currentDate.getUTCDay() + 1) % 7;
  const activeHijriYear = Number(data.years.find((y) => y.detail === "نشطة")?.name ?? 1448);

  const changeMonth = (n: number) => {
    const d = new Date(Date.UTC(year, month + n, 1));
    setYear(d.getUTCFullYear());
    setMonth(d.getUTCMonth());
  };

  const hijriMonthsAr = [
    "محرم",
    "صفر",
    "ربيع الأول",
    "ربيع الآخر",
    "جمادى الأولى",
    "جمادى الآخرة",
    "رجب",
    "شعبان",
    "رمضان",
    "شوال",
    "ذو القعدة",
    "ذو الحجة",
  ];

  const adjustOffset = async (delta: number) => {
    const nextOffset = clampOffset(data.offset + delta);
    await executeApi(
      () =>
        apiFetch("/api/admin/config/hijri-rules", {
          method: "PUT",
          body: JSON.stringify({
            hijriYear: activeHijriYear,
            hijriMonth: hijriMonthRule,
            offsetDays: nextOffset,
            reasonAr: `تعديل مواءمة شهر ${hijriMonthsAr[hijriMonthRule - 1]} (${nextOffset >= 0 ? `+${nextOffset}` : nextOffset})`,
          }),
        }),
      "تحديث إزاحة التقويم الهجري",
    );
  };

  return (
    <>
      <PageHead
        eyebrow="إدارة الزمن والترقيم · SCR-30"
        title="السنوات الهجرية والتقويم"
        description="سنوات مالية معتمدة، ترقيم ذري SQL SEQUENCE، وتقويم هجري معزول عن ساعة جهاز العميل."
      >
        <Button
          secondary
          onClick={() => {
            const maxY = Math.max(
              activeHijriYear,
              ...data.years.map((y) => Number(y.name) || 1448),
            );
            setNewHijriYear(maxY + 1);
            setOpenYearModal(true);
          }}
        >
          <Plus size={14} /> فتح سنة هجرية جديدة
        </Button>
        <Button onClick={() => setHoliday(true)}>
          <Plus size={15} /> إضافة إجازة رسمية
        </Button>
      </PageHead>

      <div className="alert" style={{ marginBottom: 14 }}>
        <span>
          <strong>كيف تعمل السنوات الهجرية؟</strong> السنة <strong>النشطة</strong> هي التي تُسجّل فيها
          المعاملات الجديدة بالترقيم الذري. أما السنوات <strong>المغلقة (السابقة)</strong> فمحفوظة
          للقراءة والبحث والتقارير فقط لحماية الأرشيف التاريخي (ويمكن تحديد الموظفين المخوّلين
          بقراءتها من شاشة «الصلاحيات والوصول»). عند الضغط على <strong>«طلب إعادة الفتح»</strong> لا
          تُفتح السنة فوراً، بل يُرسل طلب <strong>اعتماد ثنائي (Maker-Checker)</strong> إلى شاشة{" "}
          <strong>«التفويضات والاعتمادات»</strong> ليوافق عليه مسؤول نظام ثانٍ.
        </span>
      </div>

      <div className="fiscal-grid">
        {data.years.map((y) => {
          const pendingReopen = data.approvals.some(
            (a) => a.status === "بانتظار الاعتماد" && a.title.includes(String(y.name)),
          );
          return (
            <Card
              tilt
              className={`fiscal-card ${y.detail === "نشطة" ? "fiscal-active" : ""}`}
              key={y.id}
            >
              <div>
                <CalendarDays size={22} />
                <Badge
                  tone={y.detail === "نشطة" ? "success" : pendingReopen ? "warning" : "neutral"}
                >
                  {pendingReopen ? "بانتظار اعتماد إعادة الفتح" : y.detail}
                </Badge>
              </div>
              <h2>
                {y.name} <span>هـ</span>
              </h2>
              <p>{Number(y.value).toLocaleString("ar")} معاملة مسجلة</p>
              <div style={{ display: "flex", gap: 6 }}>
                <Button
                  secondary
                  disabled={pendingReopen}
                  onClick={() => {
                    if (y.detail === "نشطة") {
                      setDetail(`السنة ${y.name} هـ نشطة حالياً وتضم التسلسلات الذرية بالخادم.`);
                    } else if (y.detail === "مفتوحة") {
                      void executeApi(
                        () =>
                          apiFetch(`/api/admin/config/fiscal-years/${y.name}/activate`, {
                            method: "POST",
                          }),
                        `تنشيط السنة الهجرية ${y.name} هـ`,
                      );
                    } else {
                      void executeApi(
                        () =>
                          apiFetch("/api/admin/governance/change-requests", {
                            method: "POST",
                            body: JSON.stringify({
                              requestType: 7,
                              targetEntityName: `إعادة فتح السنة المالية ${y.name}هـ`,
                              targetEntityId: null,
                              payloadJson: JSON.stringify({ hijriYear: Number(y.name) }),
                              previousSnapshotJson: JSON.stringify({ isClosed: true }),
                              justificationAr: `طلب إعادة فتح السنة المالية المغلقة ${y.name}هـ للمراجعة`,
                            }),
                          }),
                        "تقديم طلب اعتماد ثنائي Maker-Checker لإعادة الفتح",
                      );
                    }
                  }}
                >
                  {pendingReopen
                    ? "قيد مراجعة مسؤول ثانٍ"
                    : y.detail === "نشطة"
                      ? "عرض الضوابط"
                      : y.detail === "مفتوحة"
                        ? "تفعيل كسنة نشطة"
                        : "طلب إعادة الفتح"}
                </Button>
              </div>
            </Card>
          );
        })}
      </div>

      <div className="two-column spaced">
        <Card>
          <CardTitle
            title="الترقيم الذري SQL SEQUENCE"
            subtitle="توليد ذري معزول يمنع التكرار أو التعديل اليدوي"
          />
          <div className="settings-padding">
            <Field label="سياسة الترقيم المركزية">
              <select
                value={data.numbering}
                onChange={(e) =>
                  void executeApi(
                    () =>
                      apiFetch("/api/admin/config/settings", {
                        method: "PUT",
                        body: JSON.stringify({
                          key: "Registry:NumberingMode",
                          value:
                            e.target.value === "ترقيم مستقل حسب السرية" ? "BySecrecy" : "Unified",
                        }),
                      }),
                    "تحديث سياسة الترقيم المركزية",
                  )
                }
              >
                <option>تسلسل موحّد</option>
                <option>ترقيم مستقل حسب السرية</option>
              </select>
            </Field>
            <div className="setting-row">
              <div>
                <LockKeyhole size={17} />
                <span>قفل التعديل اليدوي مفروض من الخادم</span>
              </div>
              <Badge tone="success">مقفل إلزامياً</Badge>
            </div>
            <div className="sequence-preview">
              <Hash size={20} />
              <div>
                <small>النمط الحالي بالخادم</small>
                <strong dir="ltr">{activeHijriYear}/DIR/SEQUENCE</strong>
              </div>
              <Badge>ذري · SQL SEQUENCE</Badge>
            </div>
          </div>
        </Card>

        <Card>
          <CardTitle
            title="ضبط التقويم الهجري المعتمد"
            subtitle="توقيت الخادم المركزي UTC — معزول عن ساعة Windows"
          />
          <div className="settings-padding">
            <Field label={`الشهر الهجري المستهدف (سنة ${activeHijriYear} هـ)`}>
              <select
                value={hijriMonthRule}
                onChange={(e) => setHijriMonthRule(Number(e.target.value))}
              >
                {hijriMonthsAr.map((mName, idx) => (
                  <option key={mName} value={idx + 1}>
                    {idx + 1} — {mName}
                  </option>
                ))}
              </select>
            </Field>
            <div className="offset-controls">
              <button
                aria-label="تقليل إزاحة التقويم"
                disabled={data.offset <= -2}
                onClick={() => void adjustOffset(-1)}
              >
                <Minus size={18} />
              </button>
              <div>
                <strong dir="ltr">
                  {data.offset > 0 ? "+" : ""}
                  {data.offset}
                </strong>
                <small>يوم إزاحة</small>
              </div>
              <button
                aria-label="زيادة إزاحة التقويم"
                disabled={data.offset >= 2}
                onClick={() => void adjustOffset(1)}
              >
                <Plus size={18} />
              </button>
            </div>
            <div className="calendar-dual">
              <CalendarDays size={17} />
              <span>التاريخ الهجري الفعلي: {serverHijriDate} هـ</span>
            </div>
            <p className="caption">
              BR-08 · يسمح بإزاحة -٢ إلى +٢ يوم لمواءمة الرؤية الهلالية المعتمدة.
            </p>
          </div>
        </Card>
      </div>

      <div className="two-column spaced">
        <Card>
          <CardTitle
            title={new Intl.DateTimeFormat("ar", {
              month: "long",
              year: "numeric",
              timeZone: "UTC",
            }).format(currentDate)}
            subtitle="السبت – الأربعاء أيام عمل SLA"
          >
            <div className="month-navigation">
              <button aria-label="الشهر السابق" onClick={() => changeMonth(-1)}>
                <ChevronRight size={17} />
              </button>
              <button aria-label="الشهر التالي" onClick={() => changeMonth(1)}>
                <ChevronLeft size={17} />
              </button>
            </div>
          </CardTitle>
          <div className="calendar-grid">
            {["سبت", "أحد", "اثنين", "ثلاثاء", "أربعاء", "خميس", "جمعة"].map((d) => (
              <span className="calendar-day-name" key={d}>
                {d}
              </span>
            ))}
            {Array.from({ length: leading }, (_, i) => (
              <span key={`blank-${i}`} />
            ))}
            {Array.from({ length: count }, (_, i) => {
              const day = i + 1;
              const d = new Date(Date.UTC(year, month, day));
              const iso = d.toISOString().slice(0, 10);
              const h = data.holidays.find((x) => x.detail === iso);
              return (
                <button
                  key={i}
                  className={`${!isWorkday(d.getUTCDay()) ? "weekend" : ""} ${h ? "holiday" : ""}`}
                  onClick={() =>
                    setDetail(
                      `${iso} · ${h?.name ?? (isWorkday(d.getUTCDay()) ? "يوم عمل رسمي — يدخل في SLA" : "عطلة أسبوعية رسمية")}`,
                    )
                  }
                >
                  {day}
                  {h && <i />}
                </button>
              );
            })}
          </div>
        </Card>

        <Card>
          <CardTitle
            title="الإجازات الرسمية المعتمدة"
            subtitle="تُستثنى من احتساب مدد SLA بالخادم"
          />
          <div className="settings-padding">
            {data.holidays.map((h) => (
              <div className="holiday-row" key={h.id}>
                <div className="metric-icon">
                  <CalendarDays size={19} />
                </div>
                <div>
                  <strong>{h.name}</strong>
                  <small dir="ltr">{h.detail}</small>
                </div>
                <button
                  className="row-action"
                  aria-label={`حذف إجازة ${h.name}`}
                  onClick={() => {
                    if (!h.rawId) {
                      notify("معرّف الإجازة غير متوفر");
                      return;
                    }
                    void executeApi(
                      () =>
                        apiFetch(`/api/admin/config/holidays/${h.rawId}`, {
                          method: "DELETE",
                        }),
                      "حذف الإجازة الرسمية",
                    );
                  }}
                >
                  <Trash2 size={14} />
                </button>
              </div>
            ))}
            <div className="alert">
              <ShieldCheck size={20} /> عطلة نهاية الأسبوع المعتمدة: الخميس والجمعة
            </div>
          </div>
        </Card>
      </div>

      {holiday && (
        <Modal title="إضافة إجازة رسمية" onClose={() => setHoliday(false)}>
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch("/api/admin/config/holidays", {
                    method: "POST",
                    body: JSON.stringify({
                      nameAr: name.trim(),
                      holidayDateGregorian: date,
                      hijriDateString: serverHijriDate,
                      hijriYear: activeHijriYear,
                      isRecurringYearly: true,
                      notes: "إجازة رسمية مضافة من بوابة الحوكمة",
                    }),
                  }),
                "إضافة إجازة رسمية يمنية",
              ).then((ok) => {
                if (ok) {
                  setHoliday(false);
                  setName("");
                }
              });
            }}
          >
            <Field label="اسم الإجازة *">
              <input
                required
                placeholder="مثال: عيد الفطر المبارك"
                value={name}
                onChange={(e) => setName(e.target.value)}
              />
            </Field>
            <Field label="التاريخ الميلادي *">
              <input type="date" required value={date} onChange={(e) => setDate(e.target.value)} />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setHoliday(false)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ الإجازة</Button>
            </div>
          </form>
        </Modal>
      )}

      {detail && (
        <Modal title="تفاصيل التقويم المعتمد" onClose={() => setDetail("")}>
          <div className="alert">{detail}</div>
          <Button onClick={() => setDetail("")}>إغلاق التفاصيل</Button>
        </Modal>
      )}

      {openYearModal && (
        <Modal
          title="فتح سنة هجرية جديدة وتوليد SQL SEQUENCE"
          onClose={() => setOpenYearModal(false)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch("/api/admin/config/fiscal-years", {
                    method: "POST",
                    body: JSON.stringify({
                      hijriYear: newHijriYear,
                      nameAr: `السنة الهجرية ${newHijriYear} هـ`,
                      startDateGregorian: newYearStartDate,
                      setAsActive: newYearSetActive,
                    }),
                  }),
                `فتح السنة الهجرية ${newHijriYear} هـ وتوليد تسلسلاتها الذرية`,
              ).then((ok) => {
                if (ok) setOpenYearModal(false);
              });
            }}
          >
            <Field label="السنة الهجرية (1400..1600) *">
              <input
                type="number"
                required
                min={1400}
                max={1600}
                value={newHijriYear}
                onChange={(e) => setNewHijriYear(Number(e.target.value))}
              />
            </Field>
            <Field label="تاريخ البداية الميلادي *">
              <input
                type="date"
                required
                value={newYearStartDate}
                onChange={(e) => setNewYearStartDate(e.target.value)}
              />
            </Field>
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
                checked={newYearSetActive}
                onChange={(e) => setNewYearSetActive(e.target.checked)}
              />
              <span>اعتمادها فوراً كسنة مالية نشطة للنظام</span>
            </label>
            <div className="modal-actions">
              <Button secondary onClick={() => setOpenYearModal(false)}>
                إلغاء
              </Button>
              <Button type="submit">فتح السنة وتوليد التسلسلات</Button>
            </div>
          </form>
        </Modal>
      )}
    </>
  );
}
