import { useState } from "react";
import { ClipboardCheck, Clock3, CircleCheck, Plus, X, ShieldCheck } from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch } from "../../api/client";
import { canApprove, type Approval } from "../../lib/governance";
import {
  Button,
  Card,
  PageHead,
  FilterBar,
  Field,
  Modal,
  Badge,
  Tabs,
  useFilters,
  Pagination,
  Empty,
  DualDate,
} from "./ui";

export function Approvals() {
  const { data, currentUser, executeApi, notify } = useAdmin();
  const { q, filter, page, tab } = useFilters();
  const [decision, setDecision] = useState<{
    a: Approval;
    status: "معتمد" | "مرفوض";
  } | null>(null);
  const [reason, setReason] = useState("");
  const [showNewDelegation, setShowNewDelegation] = useState(false);
  const [delForm, setDelForm] = useState({
    delegatorUserId: "",
    delegateUserId: "",
    departmentId: "",
    startDate: new Date().toISOString().slice(0, 10),
    endDate: new Date(Date.now() + 7 * 86400_000).toISOString().slice(0, 10),
    includesSigningAuthority: true,
    includesRoutingReply: true,
    reasonAr: "",
  });

  const queue = tab !== "التفويضات المؤقتة";
  const approvals = data.approvals.filter(
    (a) => a.title.includes(q) && (!filter || a.status === filter),
  );
  const statusFn = (end: string, s: string) =>
    s === "ملغى" ? "ملغى" : new Date(`${end}T23:59:59Z`).getTime() < Date.now() ? "منتهي" : "نشط";
  const delegations = data.delegations.filter(
    (d) =>
      (d.from + d.to + d.department).includes(q) &&
      (!filter || statusFn(d.end, d.status) === filter),
  );

  const isSameMaker = (a: Approval) =>
    Boolean(currentUser?.userId && a.makerUserId && currentUser.userId === a.makerUserId) ||
    Boolean(currentUser?.fullNameAr && a.maker.trim() === currentUser.fullNameAr.trim());

  const submitDecision = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!decision) return;
    if (
      isSameMaker(decision.a) ||
      !canApprove(decision.a.maker, reason, currentUser?.fullNameAr ?? "")
    ) {
      notify("يلزم سبب موثق ومراجع غير منشئ الطلب (Maker-Checker)");
      return;
    }

    const endpoint =
      decision.status === "معتمد"
        ? `/api/admin/governance/change-requests/${decision.a.rawId}/approve`
        : `/api/admin/governance/change-requests/${decision.a.rawId}/reject`;

    const ok = await executeApi(
      () =>
        apiFetch(endpoint, {
          method: "POST",
          body: JSON.stringify({ reviewNotesAr: reason.trim() }),
        }),
      `${decision.status === "معتمد" ? "اعتماد" : "رفض"} ${decision.a.title}`,
    );
    if (ok) setDecision(null);
  };

  const openNewDelegation = () => {
    const activeUsers = data.users.filter((u) => u.status === "نشط" && u.rawId);
    setDelForm({
      delegatorUserId: activeUsers[0]?.rawId ?? "",
      delegateUserId: activeUsers[1]?.rawId ?? activeUsers[0]?.rawId ?? "",
      departmentId: data.departments[0]?.rawId ?? "",
      startDate: new Date().toISOString().slice(0, 10),
      endDate: new Date(Date.now() + 7 * 86400_000).toISOString().slice(0, 10),
      includesSigningAuthority: true,
      includesRoutingReply: true,
      reasonAr: "",
    });
    setShowNewDelegation(true);
  };

  const submitDelegation = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!delForm.delegatorUserId || !delForm.delegateUserId || !delForm.departmentId) return;
    if (delForm.delegatorUserId === delForm.delegateUserId) {
      notify("لا يمكن تفويض المستخدم إلى نفسه.");
      return;
    }
    const ok = await executeApi(
      () =>
        apiFetch("/api/admin/governance/delegations", {
          method: "POST",
          body: JSON.stringify({
            delegatorUserId: delForm.delegatorUserId,
            delegateUserId: delForm.delegateUserId,
            departmentId: delForm.departmentId,
            startDateUtc: `${delForm.startDate}T00:00:00Z`,
            endDateUtc: `${delForm.endDate}T23:59:59Z`,
            includesSigningAuthority: delForm.includesSigningAuthority,
            includesRoutingReply: delForm.includesRoutingReply,
            reasonAr: delForm.reasonAr.trim(),
          }),
        }),
      "إصدار تفويض صلاحيات مؤقت",
    );
    if (ok) setShowNewDelegation(false);
  };

  return (
    <>
      <PageHead
        eyebrow="ضبط العمليات الحساسة · SCR-28"
        title="التفويضات والاعتمادات"
        description="فصل الإنشاء عن الاعتماد الثنائي (Maker-Checker) ومنع الاعتماد الذاتي على مستوى قاعدة البيانات."
      >
        <Button onClick={openNewDelegation}>
          <Plus size={15} /> إصدار تفويض مؤقت
        </Button>
      </PageHead>
      <div className="summary-grid">
        <Card className="summary-card">
          <div>
            <p>بانتظار الاعتماد الثنائي</p>
            <strong>{data.approvals.filter((a) => a.status === "بانتظار الاعتماد").length}</strong>
          </div>
          <ClipboardCheck size={27} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>تفويضات سارية</p>
            <strong>
              {data.delegations.filter((d) => statusFn(d.end, d.status) === "نشط").length}
            </strong>
          </div>
          <Clock3 size={27} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>عمليات معتمدة</p>
            <strong>{data.approvals.filter((a) => a.status === "معتمد").length}</strong>
          </div>
          <CircleCheck size={27} />
        </Card>
      </div>

      <Card>
        <Tabs items={["الاعتماد الثنائي", "التفويضات المؤقتة"]} />
        <FilterBar
          placeholder="البحث في الطلبات..."
          options={queue ? ["بانتظار الاعتماد", "معتمد", "مرفوض"] : ["نشط", "منتهي", "ملغى"]}
        />
        {queue ? (
          <div className="approval-list">
            {approvals.slice((page - 1) * 7, page * 7).map((a) => (
              <div className="approval-card" key={a.id}>
                <div className="approval-icon">
                  <ShieldCheck size={25} />
                </div>
                <div className="approval-info">
                  <div>
                    <h3>{a.title}</h3>
                    <Badge
                      tone={
                        a.status === "بانتظار الاعتماد"
                          ? "warning"
                          : a.status === "معتمد"
                            ? "success"
                            : "danger"
                      }
                    >
                      {a.status}
                    </Badge>
                  </div>
                  <p>
                    منشئ الطلب: {a.maker} · <span dir="ltr">{a.date}</span>
                  </p>
                  {a.reason && <p>التفاصيل: {a.reason}</p>}
                  <small>Maker-Checker · يتطلب اعتماد مسؤول آخر وسببًا موثقًا</small>
                </div>
                {a.status === "بانتظار الاعتماد" && (
                  <div className="approval-actions">
                    <Button
                      secondary
                      onClick={() => {
                        setDecision({ a, status: "مرفوض" });
                        setReason("");
                      }}
                    >
                      <X size={14} /> رفض
                    </Button>
                    <Button
                      onClick={() => {
                        setDecision({ a, status: "معتمد" });
                        setReason("");
                      }}
                    >
                      <CircleCheck size={14} /> اعتماد
                    </Button>
                  </div>
                )}
              </div>
            ))}
            {!approvals.length && <Empty />}
          </div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>بالتفويض عن</th>
                  <th>المفوّض إليه</th>
                  <th>الإدارة</th>
                  <th>بداية التفويض</th>
                  <th>نهاية التفويض</th>
                  <th>التوقيع بالإنابة</th>
                  <th>الحالة</th>
                  <th>الإجراءات</th>
                </tr>
              </thead>
              <tbody>
                {delegations.slice((page - 1) * 7, page * 7).map((d) => {
                  const st = statusFn(d.end, d.status);
                  return (
                    <tr key={d.id}>
                      <td>
                        <strong>{d.from}</strong>
                      </td>
                      <td>{d.to}</td>
                      <td>
                        <div>{d.department}</div>
                        {d.reasonAr && <small>{d.reasonAr}</small>}
                      </td>
                      <td>
                        <DualDate value={d.start} />
                      </td>
                      <td>
                        <DualDate value={d.end} />
                      </td>
                      <td>
                        <Badge tone={d.includesSigningAuthority ? "success" : "neutral"}>
                          {d.includesSigningAuthority ? "يشمل التوقيع" : "إحالات فقط"}
                        </Badge>
                      </td>
                      <td>
                        <Badge
                          tone={st === "نشط" ? "success" : st === "ملغى" ? "danger" : "neutral"}
                        >
                          {st}
                        </Badge>
                      </td>
                      <td>
                        {st === "نشط" && d.rawId && (
                          <button
                            className="row-action"
                            onClick={() =>
                              void executeApi(
                                () =>
                                  apiFetch(`/api/admin/governance/delegations/${d.rawId}/cancel`, {
                                    method: "POST",
                                  }),
                                "إلغاء التفويض المؤقت",
                              )
                            }
                          >
                            إلغاء التفويض
                          </button>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        <Pagination count={queue ? approvals.length : delegations.length} />
      </Card>

      <div className="alert">
        <ShieldCheck size={21} /> لا يستطيع منشئ الطلب اعتماد طلبه بنفسه؛ جميع قرارات الاعتماد
        والتفويض موثقة في SQL Server.
      </div>

      {decision && (
        <Modal
          title={`${decision.status === "معتمد" ? "اعتماد" : "رفض"} العملية الحساسة`}
          onClose={() => setDecision(null)}
        >
          <h3>{decision.a.title}</h3>
          {isSameMaker(decision.a) && (
            <div className="alert danger">
              أنت منشئ هذا الطلب؛ يمنع النظام الاعتماد الذاتي ويلزم مراجع آخر.
            </div>
          )}
          <form onSubmit={submitDecision}>
            <Field label="السبب الإلزامي للقرار">
              <textarea
                required
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder="دوّن مبررات القرار المؤسسي..."
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setDecision(null)}>
                إلغاء
              </Button>
              <Button disabled={isSameMaker(decision.a)} type="submit">
                تأكيد القرار
              </Button>
            </div>
          </form>
        </Modal>
      )}

      {showNewDelegation && (
        <Modal
          title="إصدار تفويض صلاحيات مؤقت (بالإنابة)"
          onClose={() => setShowNewDelegation(false)}
        >
          <form onSubmit={submitDelegation}>
            <Field label="المُفوِّض (صاحب الصلاحية الأصلية) *">
              <select
                required
                value={delForm.delegatorUserId}
                onChange={(e) => setDelForm({ ...delForm, delegatorUserId: e.target.value })}
              >
                {data.users
                  .filter((u) => u.rawId && u.status === "نشط" && !u.excludeFromInboxes)
                  .map((u) => (
                    <option key={u.id} value={u.rawId}>
                      {data.employees.find((emp) => emp.id === u.employeeId)?.name ?? u.username} (
                      {u.role})
                    </option>
                  ))}
              </select>
            </Field>
            <Field label="المفوَّض إليه (القائم بالأعمال) *">
              <select
                required
                value={delForm.delegateUserId}
                onChange={(e) => setDelForm({ ...delForm, delegateUserId: e.target.value })}
              >
                {data.users
                  .filter((u) => u.rawId && u.status === "نشط" && !u.excludeFromInboxes)
                  .map((u) => (
                    <option key={u.id} value={u.rawId}>
                      {data.employees.find((emp) => emp.id === u.employeeId)?.name ?? u.username} (
                      {u.role})
                    </option>
                  ))}
              </select>
            </Field>
            <Field label="الإدارة المشمولة بالتفويض *">
              <select
                required
                value={delForm.departmentId}
                onChange={(e) => setDelForm({ ...delForm, departmentId: e.target.value })}
              >
                {data.departments.map((d) => (
                  <option key={d.id} value={d.rawId ?? ""}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            <div className="two-column">
              <Field label="تاريخ البداية *">
                <input
                  required
                  type="date"
                  dir="ltr"
                  value={delForm.startDate}
                  onChange={(e) => setDelForm({ ...delForm, startDate: e.target.value })}
                />
              </Field>
              <Field label="تاريخ النهاية *">
                <input
                  required
                  type="date"
                  dir="ltr"
                  value={delForm.endDate}
                  onChange={(e) => setDelForm({ ...delForm, endDate: e.target.value })}
                />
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
                checked={delForm.includesSigningAuthority}
                onChange={(e) =>
                  setDelForm({ ...delForm, includesSigningAuthority: e.target.checked })
                }
              />
              <span>منح صلاحية التوقيع الإلكتروني بالإنابة</span>
            </label>
            <label
              style={{
                display: "flex",
                alignItems: "center",
                gap: 8,
                marginBlock: 8,
                fontSize: 13,
                cursor: "pointer",
              }}
            >
              <input
                type="checkbox"
                checked={delForm.includesRoutingReply}
                onChange={(e) => setDelForm({ ...delForm, includesRoutingReply: e.target.checked })}
              />
              <span>منح صلاحية استلام الإحالات والرد والتنبيهات بالإنابة</span>
            </label>
            <Field label="مسوغ التفويض / رقم القرار الإداري *">
              <input
                required
                placeholder="مثال: تكليف بالعمل أثناء إجازة المدير"
                value={delForm.reasonAr}
                onChange={(e) => setDelForm({ ...delForm, reasonAr: e.target.value })}
              />
            </Field>
            <div className="modal-actions">
              <Button secondary onClick={() => setShowNewDelegation(false)}>
                إلغاء
              </Button>
              <Button type="submit">اعتماد التفويض</Button>
            </div>
          </form>
        </Modal>
      )}
    </>
  );
}
