import { useState } from "react";
import {
  Building2,
  ChevronDown,
  Crown,
  Plus,
  UsersRound,
  Archive,
  ShieldCheck,
  Network,
  Pencil,
  Upload,
  Download,
} from "lucide-react";
import { useAdmin } from "../../store/AdminStore";
import { apiFetch, downloadAuthorizedBlob } from "../../api/client";
import { type Department, type Employee, type Section } from "../../lib/governance";
import { BulkImportModal } from "./BulkImportModal";
import { Button, Card, PageHead, FilterBar, Field, Modal, Badge, useFilters, Empty } from "./ui";

export function Organization() {
  const { data, executeApi, refreshData } = useAdmin();
  const { q } = useFilters();
  const [expanded, setExpanded] = useState<number[]>([1, 2, 3, 4]);
  const [modal, setModal] = useState<"" | "dept" | "section" | "emp">("");
  const [editDept, setEditDept] = useState<Department | null>(null);
  const [editSection, setEditSection] = useState<Section | null>(null);
  const [editEmployee, setEditEmployee] = useState<Employee | null>(null);
  const [showImport, setShowImport] = useState(false);

  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [parentRawId, setParentRawId] = useState("");
  const [leaderEmpRawId, setLeaderEmpRawId] = useState("");
  const [empJobTitle, setEmpJobTitle] = useState("موظف إداري");
  const [empDeptRawId, setEmpDeptRawId] = useState("");
  const [empSecRawId, setEmpSecRawId] = useState("");

  const filtered = data.departments.filter(
    (d) =>
      !q ||
      d.name.includes(q) ||
      data.employees.some((e) => e.name.includes(q) && e.departmentRawId === d.rawId),
  );

  const openDeptModal = (dept: Department | null) => {
    setEditDept(dept);
    setCode(dept?.code ?? `DEP-${Date.now().toString().slice(-4)}`);
    setName(dept?.name ?? "");
    setParentRawId(dept?.parentDepartmentRawId ?? "");
    setLeaderEmpRawId(dept?.managerEmployeeRawId ?? "");
    setModal("dept");
  };

  const openSectionModal = (sec: Section | null, defaultDeptRawId = "") => {
    setEditSection(sec);
    setCode(sec?.code ?? `SEC-${Date.now().toString().slice(-4)}`);
    setName(sec?.name ?? "");
    setParentRawId(sec?.departmentRawId ?? defaultDeptRawId ?? data.departments[0]?.rawId ?? "");
    setLeaderEmpRawId(sec?.headEmployeeRawId ?? "");
    setModal("section");
  };

  const openEmpModal = (emp: Employee | null, defaultDeptRawId = "", defaultSecRawId = "") => {
    setEditEmployee(emp);
    setCode(emp?.employeeNumber ?? `EMP-${Date.now().toString().slice(-4)}`);
    setName(emp?.name ?? "");
    setEmpJobTitle(emp?.jobTitleAr ?? "موظف إداري");
    setEmpDeptRawId(emp?.departmentRawId ?? defaultDeptRawId ?? data.departments[0]?.rawId ?? "");
    setEmpSecRawId(emp?.sectionRawId ?? defaultSecRawId ?? "");
    setModal("emp");
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (modal === "dept") {
      if (editDept?.rawId) {
        const ok = await executeApi(
          () =>
            apiFetch(`/api/admin/governance/departments/${editDept.rawId}`, {
              method: "PUT",
              body: JSON.stringify({
                nameAr: name.trim(),
                parentDepartmentId: parentRawId || null,
                managerEmployeeId: leaderEmpRawId || null,
                displayOrder: editDept.displayOrder ?? 1,
                isActive: editDept.active !== false,
              }),
            }),
          "تحديث بيانات الإدارة والهيكل",
        );
        if (ok) setModal("");
      } else {
        const ok = await executeApi(
          () =>
            apiFetch("/api/admin/governance/departments", {
              method: "POST",
              body: JSON.stringify({
                code: code.trim(),
                nameAr: name.trim(),
                parentDepartmentId: parentRawId || null,
                displayOrder: data.departments.length + 1,
              }),
            }),
          "إضافة إدارة جديدة",
        );
        if (ok) setModal("");
      }
    } else if (modal === "section") {
      if (editSection?.rawId) {
        const ok = await executeApi(
          () =>
            apiFetch(`/api/admin/governance/sections/${editSection.rawId}`, {
              method: "PUT",
              body: JSON.stringify({
                departmentId: parentRawId,
                nameAr: name.trim(),
                headEmployeeId: leaderEmpRawId || null,
                displayOrder: editSection.displayOrder ?? 1,
                isActive: editSection.active !== false,
              }),
            }),
          "تحديث بيانات القسم الإداري",
        );
        if (ok) setModal("");
      } else {
        const ok = await executeApi(
          () =>
            apiFetch("/api/admin/governance/sections", {
              method: "POST",
              body: JSON.stringify({
                departmentId: parentRawId,
                code: code.trim(),
                nameAr: name.trim(),
                displayOrder: data.sections.length + 1,
              }),
            }),
          "إضافة قسم إداري جديد",
        );
        if (ok) setModal("");
      }
    } else if (modal === "emp") {
      if (editEmployee?.rawId) {
        const ok = await executeApi(
          () =>
            apiFetch(`/api/admin/employees/${editEmployee.rawId}`, {
              method: "PUT",
              body: JSON.stringify({
                fullNameAr: name.trim(),
                jobTitleAr: empJobTitle.trim(),
                departmentId: empDeptRawId,
                sectionId: empSecRawId || null,
                isActive: editEmployee.status !== "مؤرشف",
              }),
            }),
          "تحديث ملف الموظف",
        );
        if (ok) setModal("");
      } else {
        const ok = await executeApi(
          () =>
            apiFetch("/api/admin/employees", {
              method: "POST",
              body: JSON.stringify({
                employeeNumber: code.trim(),
                fullNameAr: name.trim(),
                jobTitleAr: empJobTitle.trim(),
                departmentId: empDeptRawId,
                sectionId: empSecRawId || null,
              }),
            }),
          "إضافة موظف مستقل جديد",
        );
        if (ok) setModal("");
      }
    }
  };

  return (
    <>
      <PageHead
        eyebrow="التنظيم المؤسسي · SCR-27"
        title="الهيكل الإداري"
        description="إدارات هرمية متعددة المستويات، أقسام، وموظفون مستقلون مرتبطون بقاعدة البيانات مع حماية BR-07."
      >
        <Button
          secondary
          onClick={() =>
            void downloadAuthorizedBlob(
              "/api/admin/import/export/organization.xlsx",
              "tarasol-organization-current.xlsx",
            )
          }
        >
          <Download size={14} /> تصدير الهيكل الحالي Excel
        </Button>
        <Button secondary onClick={() => setShowImport(true)}>
          <Upload size={14} /> استيراد جماعي Excel
        </Button>
        <Button secondary onClick={() => openEmpModal(null)}>
          <Plus size={14} /> إضافة موظف
        </Button>
        <Button secondary onClick={() => openSectionModal(null)}>
          <Plus size={14} /> إضافة قسم
        </Button>
        <Button onClick={() => openDeptModal(null)}>
          <Plus size={15} /> إضافة إدارة
        </Button>
      </PageHead>

      <div className="summary-grid">
        <Card className="summary-card">
          <div>
            <p>الإدارات</p>
            <strong>{data.departments.length}</strong>
          </div>
          <Building2 size={27} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>الأقسام</p>
            <strong>{data.sections.length}</strong>
          </div>
          <Network size={27} />
        </Card>
        <Card className="summary-card">
          <div>
            <p>الموظفون</p>
            <strong>{data.employees.filter((e) => !e.archived).length}</strong>
          </div>
          <UsersRound size={27} />
        </Card>
      </div>

      <Card>
        <FilterBar placeholder="البحث في الهيكل الإداري..." options={[]} />
        <div className="org-tree">
          {filtered.map((d) => {
            const parentDept = d.parentDepartmentRawId
              ? data.departments.find((p) => p.rawId === d.parentDepartmentRawId)
              : undefined;
            const managerEmp = d.managerEmployeeRawId
              ? data.employees.find((e) => e.rawId === d.managerEmployeeRawId)
              : undefined;
            const deptDirectEmployees = data.employees.filter(
              (e) => e.departmentRawId === d.rawId && !e.sectionRawId && !e.archived,
            );

            return (
              <div className="org-department" key={d.id}>
                <div
                  className="org-header"
                  style={{ display: "flex", alignItems: "center", justifyContent: "space-between" }}
                >
                  <button
                    type="button"
                    style={{
                      all: "unset",
                      cursor: "pointer",
                      display: "flex",
                      alignItems: "center",
                      gap: 12,
                      flex: 1,
                    }}
                    onClick={() =>
                      setExpanded(
                        expanded.includes(d.id)
                          ? expanded.filter((x) => x !== d.id)
                          : [...expanded, d.id],
                      )
                    }
                  >
                    <div className="metric-icon">
                      <Building2 size={19} />
                    </div>
                    <div>
                      <strong>
                        {d.name} {parentDept ? `← تابعة لـ (${parentDept.name})` : ""}
                      </strong>
                      <small>
                        {data.sections.filter((s) => s.departmentId === d.id).length} أقسام ·{" "}
                        {
                          data.employees.filter((e) => e.departmentRawId === d.rawId && !e.archived)
                            .length
                        }{" "}
                        موظفين {managerEmp ? `· المدير: ${managerEmp.name}` : ""}
                      </small>
                    </div>
                    <Badge tone="neutral">{d.code ?? "إدارة"}</Badge>
                    <ChevronDown className={expanded.includes(d.id) ? "rotated" : ""} size={17} />
                  </button>
                  <div style={{ display: "flex", gap: 6 }}>
                    <button
                      type="button"
                      className="row-action"
                      aria-label={`تعديل إدارة ${d.name}`}
                      onClick={() => openDeptModal(d)}
                    >
                      <Pencil size={13} />
                    </button>
                    <button
                      type="button"
                      className="row-action"
                      aria-label={`تعطيل إدارة ${d.name}`}
                      onClick={() =>
                        void executeApi(
                          () =>
                            apiFetch(`/api/admin/governance/departments/${d.rawId}/deactivate`, {
                              method: "POST",
                            }),
                          `تعطيل إدارة ${d.name}`,
                        )
                      }
                    >
                      <Archive size={13} />
                    </button>
                  </div>
                </div>

                {expanded.includes(d.id) && (
                  <div className="org-sections">
                    {deptDirectEmployees.length > 0 && (
                      <div className="org-section">
                        <div className="org-section-head">
                          <h3>موظفو الإدارة مباشرة (بدون قسم)</h3>
                        </div>
                        <div className="org-employees">
                          {deptDirectEmployees.map((e) => (
                            <div className="org-employee" key={e.id}>
                              <div className="avatar">{e.name.slice(0, 2)}</div>
                              <span>
                                {e.name} <small>({e.jobTitleAr})</small>
                              </span>
                              {(e.hasUserAccount ||
                                data.users.some((u) => u.employeeId === e.id)) && (
                                <ShieldCheck size={13} className="linked-employee" />
                              )}
                              <button
                                className="row-action"
                                aria-label={`تعديل ${e.name}`}
                                onClick={() => openEmpModal(e)}
                              >
                                <Pencil size={12} />
                              </button>
                              <button
                                className="row-action"
                                aria-label={`أرشفة ${e.name}`}
                                onClick={() =>
                                  void executeApi(
                                    () =>
                                      apiFetch(`/api/admin/employees/${e.rawId}/archive`, {
                                        method: "POST",
                                      }),
                                    `أرشفة الموظف ${e.name}`,
                                  )
                                }
                              >
                                <Archive size={12} />
                              </button>
                            </div>
                          ))}
                        </div>
                      </div>
                    )}

                    {data.sections
                      .filter((s) => s.departmentId === d.id)
                      .map((s) => (
                        <div className="org-section" key={s.id}>
                          <div className="org-section-head">
                            <h3>{s.name}</h3>
                            <span>
                              <Crown size={13} /> {s.manager} ({s.code ?? "قسم"})
                            </span>
                            <button
                              className="row-action"
                              aria-label={`تعديل ${s.name}`}
                              onClick={() => openSectionModal(s)}
                            >
                              <Pencil size={13} />
                            </button>
                            <button
                              className="row-action"
                              aria-label={`تعطيل ${s.name}`}
                              onClick={() =>
                                void executeApi(
                                  () =>
                                    apiFetch(
                                      `/api/admin/governance/sections/${s.rawId}/deactivate`,
                                      {
                                        method: "POST",
                                      },
                                    ),
                                  `تعطيل قسم ${s.name}`,
                                )
                              }
                            >
                              <Archive size={13} />
                            </button>
                          </div>
                          <div className="org-employees">
                            {data.employees
                              .filter((e) => e.sectionRawId === s.rawId && !e.archived)
                              .map((e) => (
                                <div className="org-employee" key={e.id}>
                                  <div className="avatar">{e.name.slice(0, 2)}</div>
                                  <span>{e.name}</span>
                                  {(e.hasUserAccount ||
                                    data.users.some((u) => u.employeeId === e.id)) && (
                                    <ShieldCheck size={13} className="linked-employee" />
                                  )}
                                  <button
                                    className="row-action"
                                    aria-label={`تعديل ${e.name}`}
                                    onClick={() => openEmpModal(e)}
                                  >
                                    <Pencil size={12} />
                                  </button>
                                  <button
                                    className="row-action"
                                    aria-label={`أرشفة ${e.name}`}
                                    onClick={() =>
                                      void executeApi(
                                        () =>
                                          apiFetch(`/api/admin/employees/${e.rawId}/archive`, {
                                            method: "POST",
                                          }),
                                        `أرشفة الموظف ${e.name}`,
                                      )
                                    }
                                  >
                                    <Archive size={12} />
                                  </button>
                                </div>
                              ))}
                          </div>
                        </div>
                      ))}
                    <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
                      <button
                        className="org-add"
                        onClick={() => openSectionModal(null, d.rawId ?? "")}
                      >
                        <Plus size={13} /> إضافة قسم إلى {d.name}
                      </button>
                      <button className="org-add" onClick={() => openEmpModal(null, d.rawId ?? "")}>
                        <Plus size={13} /> إضافة موظف إلى {d.name}
                      </button>
                    </div>
                  </div>
                )}
              </div>
            );
          })}
          {!filtered.length && <Empty />}
        </div>
      </Card>

      {modal && (
        <Modal
          title={
            modal === "dept"
              ? editDept
                ? "تعديل إدارة في الهيكل"
                : "إضافة إدارة جديدة"
              : modal === "section"
                ? editSection
                  ? "تعديل قسم إداري"
                  : "إضافة قسم إداري"
                : editEmployee
                  ? "تعديل بيانات الموظف"
                  : "إضافة موظف مستقل"
          }
          onClose={() => setModal("")}
        >
          <form onSubmit={submit}>
            {modal === "dept" && (
              <>
                <Field label="الرمز المؤسسي">
                  <input
                    required
                    dir="ltr"
                    disabled={Boolean(editDept)}
                    value={code}
                    onChange={(e) => setCode(e.target.value)}
                  />
                </Field>
                <Field label="الاسم الرسمي *">
                  <input
                    required
                    placeholder="مثال: الإدارة العامة للمشاريع"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                  />
                </Field>
                <Field label="الإدارة الأب (اختيارية لتكوين شجرة متعددة المستويات)">
                  <select value={parentRawId} onChange={(e) => setParentRawId(e.target.value)}>
                    <option value="">— إدارة عليا مستقلة (بدون أب) —</option>
                    {data.departments
                      .filter((d) => d.rawId !== editDept?.rawId)
                      .map((d) => (
                        <option key={d.id} value={d.rawId}>
                          {d.name}
                        </option>
                      ))}
                  </select>
                </Field>
                {editDept && (
                  <Field label="مدير الإدارة (اختياري)">
                    <select
                      value={leaderEmpRawId}
                      onChange={(e) => setLeaderEmpRawId(e.target.value)}
                    >
                      <option value="">— غير محدد —</option>
                      {data.employees
                        .filter((e) => !e.archived)
                        .map((emp) => (
                          <option key={emp.id} value={emp.rawId}>
                            {emp.name}
                          </option>
                        ))}
                    </select>
                  </Field>
                )}
              </>
            )}

            {modal === "section" && (
              <>
                <Field label="الإدارة التابعة لها *">
                  <select
                    required
                    value={parentRawId}
                    onChange={(e) => setParentRawId(e.target.value)}
                  >
                    {data.departments.map((d) => (
                      <option key={d.id} value={d.rawId}>
                        {d.name}
                      </option>
                    ))}
                  </select>
                </Field>
                <Field label="الرمز المؤسسي">
                  <input
                    required
                    dir="ltr"
                    disabled={Boolean(editSection)}
                    value={code}
                    onChange={(e) => setCode(e.target.value)}
                  />
                </Field>
                <Field label="الاسم الرسمي للقسم *">
                  <input
                    required
                    placeholder="مثال: قسم العقود والمناقصات"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                  />
                </Field>
                {editSection && (
                  <Field label="رئيس القسم (اختياري)">
                    <select
                      value={leaderEmpRawId}
                      onChange={(e) => setLeaderEmpRawId(e.target.value)}
                    >
                      <option value="">— غير محدد —</option>
                      {data.employees
                        .filter((e) => !e.archived)
                        .map((emp) => (
                          <option key={emp.id} value={emp.rawId}>
                            {emp.name}
                          </option>
                        ))}
                    </select>
                  </Field>
                )}
              </>
            )}

            {modal === "emp" && (
              <>
                <Field label="الرقم الوظيفي *">
                  <input
                    required
                    dir="ltr"
                    disabled={Boolean(editEmployee)}
                    value={code}
                    onChange={(e) => setCode(e.target.value)}
                  />
                </Field>
                <Field label="الاسم الكامل للموظف *">
                  <input
                    required
                    placeholder="الاسم الثلاثي أو الرباعي..."
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                  />
                </Field>
                <Field label="المسمى الوظيفي *">
                  <input
                    required
                    placeholder="مثال: أخصائي إداري"
                    value={empJobTitle}
                    onChange={(e) => setEmpJobTitle(e.target.value)}
                  />
                </Field>
                <Field label="الإدارة *">
                  <select
                    required
                    value={empDeptRawId}
                    onChange={(e) => {
                      setEmpDeptRawId(e.target.value);
                      setEmpSecRawId("");
                    }}
                  >
                    {data.departments.map((d) => (
                      <option key={d.id} value={d.rawId}>
                        {d.name}
                      </option>
                    ))}
                  </select>
                </Field>
                <Field label="القسم (اختياري)">
                  <select value={empSecRawId} onChange={(e) => setEmpSecRawId(e.target.value)}>
                    <option value="">— تبعية مباشرة للإدارة —</option>
                    {data.sections
                      .filter((s) => s.departmentRawId === empDeptRawId)
                      .map((s) => (
                        <option key={s.id} value={s.rawId}>
                          {s.name}
                        </option>
                      ))}
                  </select>
                </Field>
              </>
            )}

            <div className="modal-actions">
              <Button secondary onClick={() => setModal("")}>
                إلغاء
              </Button>
              <Button type="submit">حفظ في قاعدة البيانات</Button>
            </div>
          </form>
        </Modal>
      )}

      {showImport && (
        <BulkImportModal
          title="الاستيراد الجماعي للهيكل والموظفين (Excel / CSV)"
          templatePath="/api/admin/import/templates/organization.xlsx"
          templateFileName="tarasol-organization-template.xlsx"
          exportPath="/api/admin/import/export/organization.xlsx"
          exportFileName="tarasol-organization-current.xlsx"
          importEndpoint="/api/admin/import/organization"
          onDone={refreshData}
          onClose={() => setShowImport(false)}
        />
      )}
    </>
  );
}
