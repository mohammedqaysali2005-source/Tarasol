import { useState } from "react";
import { Plus, Pencil, Workflow, Save, Trash2, Upload, Download } from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch, downloadAuthorizedBlob } from "../../api/client";
import { BrandingStudio } from "./BrandingStudio";
import { LettersAndLabelsStudio } from "./LettersAndLabelsStudio";
import { ReportsStudio } from "./ReportsStudio";
import { StampsAndCertsStudio } from "./StampsAndCertsStudio";
import { DesktopUpdatesSettings } from "./DesktopUpdatesSettings";
import type { Item } from "../../lib/governance";
import { BulkImportModal } from "./BulkImportModal";
import {
  Button,
  Card,
  CardTitle,
  PageHead,
  FilterBar,
  Field,
  Modal,
  Badge,
  Tabs,
  Toggle,
  useFilters,
  Pagination,
  Empty,
} from "./ui";

const tabs = [
  "الهوية والترويسة",
  "قوالب المسارات وSLA",
  "المرجعيات والجهات الخارجية",
  "الخطابات والملصقات",
  "استوديو التقارير الـ 28",
  "الأختام والشهادات",
  "تحديثات تطبيق الموظفين",
];

export function Config() {
  const { data, executeApi, refreshData } = useAdmin();
  const { tab, q, page, filter } = useFilters();
  const current = tabs.includes(tab) ? tab : tabs[0];
  const [edit, setEdit] = useState<Item | null | undefined>(undefined);
  const [lookupEdit, setLookupEdit] = useState<Item | null | undefined>(undefined);
  const [showEntityImport, setShowEntityImport] = useState(false);
  const [showAddSla, setShowAddSla] = useState(false);
  const [form, setForm] = useState({ name: "", detail: "", value: "" });
  const [lookupForm, setLookupForm] = useState({
    category: "Classification",
    code: "",
    nameAr: "",
    displayOrder: 1,
  });
  const [slaDrafts, setSlaDrafts] = useState<Record<number, number>>({});
  const [newSla, setNewSla] = useState({
    priority: 1,
    targetResponseWorkdays: 5,
    warningThresholdPercent: 75,
    escalationToManagerWorkdays: 6,
    escalationToExecutiveWorkdays: 8,
  });
  const [referenceTab, setReferenceTab] = useState<"entities" | "references">("entities");

  const items = data[referenceTab].filter(
    (i) => (i.name + i.detail + i.value).includes(q) && (!filter || i.detail.includes(filter)),
  );

  const openEntity = (item: Item | null) => {
    setEdit(item);
    setForm(
      item
        ? { name: item.name, detail: item.detail, value: item.value }
        : {
            name: "",
            detail: "جهة / مؤسسة",
            value: `EXT-${Date.now().toString().slice(-3)}`,
          },
    );
  };

  const saveEntity = async (e: React.FormEvent) => {
    e.preventDefault();
    if (edit?.rawId) {
      const ok = await executeApi(
        () =>
          apiFetch(`/api/directory/external-entities/${edit.rawId}`, {
            method: "PUT",
            body: JSON.stringify({
              nameAr: form.name.trim(),
              entityTypeAr: form.detail.trim(),
              governorateAr:
                (edit as unknown as { governorateAr?: string | null }).governorateAr ?? null,
              phone: (edit as unknown as { phone?: string | null }).phone ?? null,
              email: (edit as unknown as { email?: string | null }).email ?? null,
              addressAr: (edit as unknown as { addressAr?: string | null }).addressAr ?? null,
              isActive: edit.active !== false,
            }),
          }),
        "تحديث بيانات الجهة الخارجية",
      );
      if (ok) setEdit(undefined);
    } else {
      const ok = await executeApi(
        () =>
          apiFetch("/api/directory/external-entities", {
            method: "POST",
            body: JSON.stringify({
              code: form.value.trim(),
              nameAr: form.name.trim(),
              entityTypeAr: form.detail.trim(),
              governorateAr: "المنطقة الوسطى / الشرقية",
            }),
          }),
        "إضافة جهة خارجية جديدة",
      );
      if (ok) setEdit(undefined);
    }
  };

  const openLookup = (item: Item | null) => {
    setLookupEdit(item);
    setLookupForm(
      item
        ? {
            category: item.detail,
            code: item.value,
            nameAr: item.name,
            displayOrder: item.displayOrder ?? 1,
          }
        : {
            category: "Classification",
            code: `REF_${Date.now().toString().slice(-4)}`,
            nameAr: "",
            displayOrder: data.references.length + 1,
          },
    );
  };

  const saveLookup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (lookupEdit?.rawId) {
      const ok = await executeApi(
        () =>
          apiFetch(`/api/admin/config/lookups/${lookupEdit.rawId}`, {
            method: "PUT",
            body: JSON.stringify({
              category: lookupForm.category.trim(),
              nameAr: lookupForm.nameAr.trim(),
              displayOrder: lookupForm.displayOrder,
              isActive: true,
            }),
          }),
        "تحديث العنصر المرجعي",
      );
      if (ok) setLookupEdit(undefined);
    } else {
      const ok = await executeApi(
        () =>
          apiFetch("/api/admin/config/lookups", {
            method: "POST",
            body: JSON.stringify({
              category: lookupForm.category.trim(),
              code: lookupForm.code.trim(),
              nameAr: lookupForm.nameAr.trim(),
              displayOrder: lookupForm.displayOrder,
            }),
          }),
        "إضافة عنصر مرجعي جديد",
      );
      if (ok) setLookupEdit(undefined);
    }
  };

  return (
    <>
      <PageHead
        eyebrow="تهيئة النظام والمرجعيات · SCR-29"
        title="الإعدادات والمرجعيات"
        description="سياسات مستوى الخدمة والجهات الخارجية والقوائم المرجعية وقوالب الطباعة المعتمدة."
      >
        {current === "قوالب المسارات وSLA" && (
          <Button secondary onClick={() => setShowAddSla(true)}>
            <Plus size={14} /> إضافة سياسة SLA
          </Button>
        )}
        {current === "المرجعيات والجهات الخارجية" && referenceTab === "entities" && (
          <>
            <Button
              secondary
              onClick={() =>
                void downloadAuthorizedBlob(
                  "/api/admin/import/export/external-entities.xlsx",
                  "tarasol-external-entities-current.xlsx",
                )
              }
            >
              <Download size={14} /> تصدير الجهات الحالية Excel
            </Button>
            <Button secondary onClick={() => setShowEntityImport(true)}>
              <Upload size={14} /> استيراد جماعي Excel
            </Button>
            <Button onClick={() => openEntity(null)}>
              <Plus size={15} /> إضافة جهة خارجية
            </Button>
          </>
        )}
        {current === "المرجعيات والجهات الخارجية" && referenceTab === "references" && (
          <Button onClick={() => openLookup(null)}>
            <Plus size={15} /> إضافة عنصر مرجعي
          </Button>
        )}
      </PageHead>

      <Card>
        <Tabs items={tabs} />
        {current === "الهوية والترويسة" ? (
          <BrandingStudio />
        ) : current === "قوالب المسارات وSLA" ? (
          <>
            <div className="workflow-list" style={{ paddingTop: 16 }}>
              {data.workflows.map((w) => (
                <div className="workflow-card" key={w.id}>
                  <div className="metric-icon">
                    <Workflow size={24} />
                  </div>
                  <div>
                    <h3>{w.name}</h3>
                    <p>{w.detail}</p>
                    <Badge tone="neutral">{w.value}</Badge>
                  </div>
                </div>
              ))}
            </div>
            <CardTitle
              title="إشعارات المتابعة المقيّدة بين المدراء"
              subtitle="يحصر إشعارات المتابعة داخل المعاملة بين المُحيل والمُحال إليه فقط، ويمنع المراسلات الجانبية مع أطراف خارج مسار الإحالة"
            />
            <div
              style={{ padding: "8px 20px 20px", display: "flex", alignItems: "center", gap: 12 }}
            >
              <Toggle
                label="تفعيل إشعارات المتابعة المقيّدة ضمن نطاق الإحالة"
                checked={data.enableScopedManagerNotifications ?? true}
                onChange={(val) =>
                  void executeApi(
                    () =>
                      apiFetch("/api/admin/config/settings", {
                        method: "PUT",
                        body: JSON.stringify({
                          key: "Workflow:EnableScopedManagerNotifications",
                          value: val ? "true" : "false",
                          category: "Workflow",
                          descriptionAr:
                            "تفعيل إشعارات وتواصل المدراء المقيّد ضمن نطاق الإحالة الأولى والمباشرة (BR-COMM-SCOPE)",
                        }),
                      }),
                    val ? "تفعيل إشعارات المتابعة المقيّدة" : "تعطيل إشعارات المتابعة المقيّدة",
                  )
                }
              />
              <span style={{ fontSize: 13 }}>
                {data.enableScopedManagerNotifications !== false
                  ? "مفعّل — يُسمح بالإشعارات بين أطراف الإحالة فقط"
                  : "معطّل — إشعارات المتابعة الجانبية موقوفة مؤقتاً"}
              </span>
            </div>

            <CardTitle
              title="مصفوفة SLA المعتمدة في الخادم"
              subtitle="تُحتسب تلقائياً وفق أيام العمل الرسمية المحددة: السبت إلى الأربعاء"
            />
            <div className="sla-grid">
              {data.sla.map((s) => {
                const currentDays = slaDrafts[s.id] ?? Number(s.value);
                return (
                  <div key={s.id} style={{ display: "flex", gap: 8, alignItems: "flex-end" }}>
                    <Field label={`${s.name} · أيام العمل`}>
                      <input
                        type="number"
                        min={1}
                        max={120}
                        value={currentDays}
                        onChange={(e) =>
                          setSlaDrafts((prev) => ({
                            ...prev,
                            [s.id]: Math.max(1, Number(e.target.value)),
                          }))
                        }
                      />
                    </Field>
                    <Button
                      secondary
                      onClick={() => {
                        if (!s.rawId) return;
                        void executeApi(
                          () =>
                            apiFetch(`/api/admin/config/sla-policies/${s.rawId}`, {
                              method: "PUT",
                              body: JSON.stringify({
                                targetResponseWorkdays: currentDays,
                                warningThresholdPercent: s.warningThresholdPercent ?? 75,
                                escalationToManagerWorkdays: Math.max(
                                  currentDays,
                                  s.escalationToManagerWorkdays ?? currentDays + 1,
                                ),
                                escalationToExecutiveWorkdays: Math.max(
                                  currentDays + 1,
                                  s.escalationToExecutiveWorkdays ?? currentDays + 2,
                                ),
                                isActive: true,
                              }),
                            }),
                          `حفظ سياسة SLA (${s.name})`,
                        );
                      }}
                    >
                      <Save size={13} /> حفظ
                    </Button>
                  </div>
                );
              })}
            </div>
          </>
        ) : current === "المرجعيات والجهات الخارجية" ? (
          <>
            <div className="inline-pills">
              <button
                className={referenceTab === "entities" ? "active" : ""}
                onClick={() => setReferenceTab("entities")}
              >
                دليل الجهات الخارجية ({data.entities.length})
              </button>
              <button
                className={referenceTab === "references" ? "active" : ""}
                onClick={() => setReferenceTab("references")}
              >
                القوائم المرجعية ({data.references.length})
              </button>
            </div>
            <div className="alert" style={{ marginInline: 20, marginBottom: 12 }}>
              <span>
                {referenceTab === "entities" ? (
                  <>
                    <strong>ما هو دليل الجهات الخارجية؟</strong> هي الوزارات والهيئات والمحاكم
                    والفروع والمواطنون الذين تستقبل منهم الجهة معاملات (وارد) أو ترسل إليهم خطابات
                    (صادر). تظهر هذه القائمة مباشرةً في شاشات القيد والتقارير داخل تطبيق الموظفين.
                  </>
                ) : (
                  <>
                    <strong>ما هي القوائم المرجعية؟</strong> هي الخيارات التي تغذّي القوائم المنسدلة
                    في تطبيق الموظفين: <strong>تصنيف المعاملة</strong>، <strong>نوع الوثيقة</strong>
                    ، <strong>مصدر المعاملة</strong>، <strong>أسباب قفل/توقيف المعاملة</strong>، و
                    <strong>المحافظات</strong>. أي تعديل هنا يظهر مباشرةً للموظفين بدون إعادة برمجة.
                  </>
                )}
              </span>
            </div>
            <FilterBar placeholder="البحث في المرجعيات والجهات..." />
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>الاسم</th>
                    <th>الوصف / التصنيف</th>
                    <th>القيمة / الرمز</th>
                    <th>الإجراءات</th>
                  </tr>
                </thead>
                <tbody>
                  {items.slice((page - 1) * 7, page * 7).map((i) => (
                    <tr key={i.id}>
                      <td>
                        <strong>{i.name}</strong>
                      </td>
                      <td>{i.detail}</td>
                      <td dir="auto">{i.value}</td>
                      <td>
                        {referenceTab === "entities" ? (
                          <button className="row-action" onClick={() => openEntity(i)}>
                            <Pencil size={14} /> تعديل
                          </button>
                        ) : (
                          <div style={{ display: "flex", gap: 6 }}>
                            <button className="row-action" onClick={() => openLookup(i)}>
                              <Pencil size={14} /> تعديل
                            </button>
                            <button
                              className="row-action"
                              aria-label={`حذف ${i.name}`}
                              onClick={() => {
                                if (!i.rawId) return;
                                void executeApi(
                                  () =>
                                    apiFetch(`/api/admin/config/lookups/${i.rawId}`, {
                                      method: "DELETE",
                                    }),
                                  `حذف العنصر المرجعي ${i.name}`,
                                );
                              }}
                            >
                              <Trash2 size={14} />
                            </button>
                          </div>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {!items.length && <Empty />}
            <Pagination count={items.length} />
          </>
        ) : current === "الخطابات والملصقات" ? (
          <LettersAndLabelsStudio />
        ) : current === "الأختام والشهادات" ? (
          <StampsAndCertsStudio />
        ) : current === "تحديثات تطبيق الموظفين" ? (
          <DesktopUpdatesSettings />
        ) : (
          <ReportsStudio />
        )}
      </Card>

      {edit !== undefined && (
        <Modal
          title={edit ? "تعديل الجهة الخارجية" : "إضافة جهة خارجية جديدة"}
          onClose={() => setEdit(undefined)}
        >
          <form onSubmit={saveEntity}>
            <Field label="الرمز">
              <input
                required
                dir="ltr"
                disabled={Boolean(edit)}
                value={form.value}
                onChange={(e) => setForm({ ...form, value: e.target.value })}
              />
            </Field>
            <Field label="الاسم الرسمي *">
              <input
                required
                placeholder="مثال: المؤسسة العامة للخدمات"
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
              />
            </Field>
            <Field label="التصنيف">
              <input
                required
                placeholder="مثال: جهة خارجية / مؤسسة / فرع"
                value={form.detail}
                onChange={(e) => setForm({ ...form, detail: e.target.value })}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setEdit(undefined)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ في الخادم</Button>
            </div>
          </form>
        </Modal>
      )}

      {lookupEdit !== undefined && (
        <Modal
          title={lookupEdit ? "تعديل عنصر مرجعي" : "إضافة عنصر قائمة مرجعية"}
          onClose={() => setLookupEdit(undefined)}
        >
          <form onSubmit={saveLookup}>
            <Field label="الفئة (Category) *">
              <select
                value={lookupForm.category}
                onChange={(e) => setLookupForm({ ...lookupForm, category: e.target.value })}
              >
                <option value="Classification">تصنيف المعاملة (Classification)</option>
                <option value="DocumentType">نوع الوثيقة (DocumentType)</option>
                <option value="SourceType">مصدر المعاملة (SourceType)</option>
                <option value="LockReason">سبب قفل الإحالة (LockReason)</option>
                <option value="Governorate">محافظة (Governorate)</option>
              </select>
            </Field>
            <Field label="الرمز البرمجي *">
              <input
                required
                dir="ltr"
                disabled={Boolean(lookupEdit)}
                value={lookupForm.code}
                onChange={(e) => setLookupForm({ ...lookupForm, code: e.target.value })}
              />
            </Field>
            <Field label="المسمى العربي *">
              <input
                required
                placeholder="أدخل المسمى العربي للعنصر..."
                value={lookupForm.nameAr}
                onChange={(e) => setLookupForm({ ...lookupForm, nameAr: e.target.value })}
              />
            </Field>
            <Field label="ترتيب العرض">
              <input
                type="number"
                min={1}
                value={lookupForm.displayOrder}
                onChange={(e) =>
                  setLookupForm({ ...lookupForm, displayOrder: Number(e.target.value) })
                }
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setLookupEdit(undefined)}>
                إلغاء
              </Button>
              <Button type="submit">حفظ العنصر</Button>
            </div>
          </form>
        </Modal>
      )}

      {showAddSla && (
        <Modal title="إضافة سياسة SLA جديدة" onClose={() => setShowAddSla(false)}>
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void executeApi(
                () =>
                  apiFetch("/api/admin/config/sla-policies", {
                    method: "POST",
                    body: JSON.stringify({
                      priority: newSla.priority,
                      direction: null,
                      targetResponseWorkdays: newSla.targetResponseWorkdays,
                      warningThresholdPercent: newSla.warningThresholdPercent,
                      escalationToManagerWorkdays: newSla.escalationToManagerWorkdays,
                      escalationToExecutiveWorkdays: newSla.escalationToExecutiveWorkdays,
                    }),
                  }),
                "إضافة سياسة SLA جديدة",
              ).then((ok) => {
                if (ok) setShowAddSla(false);
              });
            }}
          >
            <Field label="مستوى الأولوية *">
              <select
                value={newSla.priority}
                onChange={(e) => setNewSla({ ...newSla, priority: Number(e.target.value) })}
              >
                <option value={1}>عادي</option>
                <option value={2}>مهم</option>
                <option value={3}>عاجل</option>
                <option value={4}>عاجل جداً</option>
              </select>
            </Field>
            <Field label="مهلة الاستجابة المستهدفة (أيام عمل) *">
              <input
                type="number"
                min={1}
                value={newSla.targetResponseWorkdays}
                onChange={(e) =>
                  setNewSla({ ...newSla, targetResponseWorkdays: Number(e.target.value) })
                }
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setShowAddSla(false)}>
                إلغاء
              </Button>
              <Button type="submit">اعتماد السياسة</Button>
            </div>
          </form>
        </Modal>
      )}

      {showEntityImport && (
        <BulkImportModal
          title="الاستيراد الجماعي للجهات الخارجية (Excel / CSV)"
          templatePath="/api/admin/import/templates/external-entities.xlsx"
          templateFileName="tarasol-external-entities-template.xlsx"
          exportPath="/api/admin/import/export/external-entities.xlsx"
          exportFileName="tarasol-external-entities-current.xlsx"
          importEndpoint="/api/admin/import/external-entities"
          onDone={refreshData}
          onClose={() => setShowEntityImport(false)}
        />
      )}
    </>
  );
}
