import { useState } from "react";
import { AlertTriangle, CheckCircle2, Download, FileSpreadsheet, Upload } from "lucide-react";
import { apiFetch, ApiError, downloadAuthorizedBlob } from "../../api/client";
import { Button, Modal } from "./ui";

interface ImportErrorRow {
  rowNumber: number;
  columnName: string;
  message: string;
}

interface BulkImportResultDto {
  dryRun: boolean;
  committed: boolean;
  totalRows: number;
  validRows: number;
  errors: ImportErrorRow[];
  createdDepartments: number;
  createdSections: number;
  createdEmployees: number;
  createdUsers: number;
  createdEntities: number;
}

export function BulkImportModal({
  title,
  templatePath,
  templateFileName,
  exportPath,
  exportFileName,
  importEndpoint,
  onDone,
  onClose,
}: {
  title: string;
  templatePath: string;
  templateFileName: string;
  exportPath?: string;
  exportFileName?: string;
  importEndpoint: string;
  onDone: () => Promise<void>;
  onClose: () => void;
}) {
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<BulkImportResultDto | null>(null);
  const [error, setError] = useState("");

  const runImport = async (dryRun: boolean) => {
    if (!file) {
      setError("يرجى اختيار ملف Excel (.xlsx) أو CSV أولاً.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      const form = new FormData();
      form.append("file", file);
      const res = await apiFetch<BulkImportResultDto>(`${importEndpoint}?dryRun=${dryRun}`, {
        method: "POST",
        body: form,
      });
      setResult(res);
      if (!dryRun && res.committed) {
        await onDone();
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحليل أو استيراد الملف المحدد.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal wide title={title} onClose={onClose}>
      <div style={{ display: "grid", gap: 14 }}>
        <div className="alert">
          <span>
            ملف <strong>«نموذج الاستيراد»</strong> يحتوي على صف مثال واحد فقط لتوضيح الأعمدة
            المطلوبة عند إضافة سجلات جديدة، وليس نسخة من بيانات النظام الحالية. لاستخراج البيانات
            المسجلة حالياً استخدم زر <strong>«تصدير البيانات الحالية»</strong>.
          </span>
        </div>

        <div
          style={{
            display: "flex",
            flexWrap: "wrap",
            gap: 10,
            alignItems: "center",
            justifyContent: "space-between",
          }}
        >
          <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
            <Button
              secondary
              onClick={() => void downloadAuthorizedBlob(templatePath, templateFileName)}
            >
              <Download size={14} /> تحميل نموذج الإدخال (مثال بصف واحد)
            </Button>
            {exportPath && exportFileName && (
              <Button
                secondary
                onClick={() => void downloadAuthorizedBlob(exportPath, exportFileName)}
              >
                <FileSpreadsheet size={14} /> تصدير البيانات الحالية (.xlsx)
              </Button>
            )}
          </div>
          <label className="btn secondary" style={{ cursor: "pointer" }}>
            <FileSpreadsheet size={14} />
            {file ? file.name : "اختيار ملف (.xlsx / .csv)"}
            <input
              type="file"
              accept=".xlsx,.csv"
              hidden
              onChange={(e) => {
                setFile(e.target.files?.[0] ?? null);
                setResult(null);
                setError("");
              }}
            />
          </label>
        </div>

        {error && (
          <div className="alert danger">
            <AlertTriangle size={18} />
            <span>{error}</span>
          </div>
        )}

        {result && (
          <div style={{ display: "grid", gap: 10 }}>
            <div className={`alert ${result.errors.length > 0 ? "danger" : ""}`}>
              {result.errors.length > 0 ? <AlertTriangle size={18} /> : <CheckCircle2 size={18} />}
              <span>
                {result.committed
                  ? `تم الاستيراد بنجاح: ${result.createdDepartments} إدارة، ${result.createdSections} قسم، ${result.createdEmployees} موظف، ${result.createdUsers} مستخدم، ${result.createdEntities} جهة خارجية.`
                  : `نتيجة الفحص المسبق: إجمالي ${result.totalRows} صف، السليم ${result.validRows}، الأخطاء ${result.errors.length}.`}
              </span>
            </div>

            {result.errors.length > 0 && (
              <div className="table-wrap" style={{ maxHeight: 220, overflowY: "auto" }}>
                <table>
                  <thead>
                    <tr>
                      <th>رقم الصف</th>
                      <th>العمود</th>
                      <th>الخطأ</th>
                    </tr>
                  </thead>
                  <tbody>
                    {result.errors.map((errRow, idx) => (
                      <tr key={idx}>
                        <td>{errRow.rowNumber}</td>
                        <td>{errRow.columnName}</td>
                        <td>{errRow.message}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}

        <div className="modal-actions">
          <Button secondary onClick={onClose}>
            إغلاق
          </Button>
          <Button secondary disabled={!file || busy} onClick={() => void runImport(true)}>
            <Upload size={14} /> فحص وتدقيق مسبق (Dry-Run)
          </Button>
          <Button
            disabled={!file || busy || Boolean(result?.errors.length)}
            onClick={() => void runImport(false)}
          >
            <CheckCircle2 size={14} /> اعتماد الاستيراد النهائي
          </Button>
        </div>
      </div>
    </Modal>
  );
}
