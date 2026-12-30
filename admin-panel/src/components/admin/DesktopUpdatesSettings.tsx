import { useEffect, useState } from "react";
import { RefreshCw, Save, ShieldAlert } from "lucide-react";
import { apiFetch } from "../../api/client";
import { useAdmin } from "../../store/AdminStore";
import { Button, CardTitle, Field, Toggle } from "./ui";

interface SettingRow {
  key: string;
  value: string;
  dataType: string;
  descriptionAr: string;
}

const UPDATE_KEYS = [
  "Client.LatestVersion",
  "Client.MinSupportedVersion",
  "Client.ReleaseNotesAr",
  "Client.UpdatesPath",
  "Client.UpdateCheckIntervalMinutes",
  "Client.AllowDowngrade",
] as const;

export function DesktopUpdatesSettings() {
  const { executeApi } = useAdmin();
  const [loading, setLoading] = useState(true);
  const [values, setValues] = useState<Record<string, string>>({
    "Client.LatestVersion": "2.2.0",
    "Client.MinSupportedVersion": "2.0.0",
    "Client.ReleaseNotesAr": "",
    "Client.UpdatesPath": "/updates",
    "Client.UpdateCheckIntervalMinutes": "60",
    "Client.AllowDowngrade": "false",
  });

  const loadSettings = async () => {
    setLoading(true);
    try {
      const rows = await apiFetch<SettingRow[]>("/api/admin/config/settings");
      const next: Record<string, string> = {};
      for (const key of UPDATE_KEYS) {
        const hit = rows.find((r) => r.key.toLowerCase() === key.toLowerCase());
        if (hit) next[key] = hit.value;
      }
      setValues((prev) => ({ ...prev, ...next }));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadSettings();
  }, []);

  const saveAll = async (e: React.FormEvent) => {
    e.preventDefault();
    await executeApi(async () => {
      for (const key of UPDATE_KEYS) {
        await apiFetch("/api/admin/config/settings", {
          method: "PUT",
          body: JSON.stringify({ key, value: values[key] ?? "" }),
        });
      }
    }, "حفظ سياسة تحديثات تطبيق الموظفين");
  };

  return (
    <form onSubmit={saveAll}>
      <CardTitle
        title="سياسة تحديث تطبيق الموظفين (Velopack)"
        subtitle="يتحكم هذا القسم بالإصدار الأحدث والحد الأدنى الإجباري وملخص التغييرات المعروض بالعربية داخل تطبيق سطح المكتب."
        action={
          <Button secondary type="button" onClick={() => void loadSettings()}>
            <RefreshCw size={14} /> تحديث القيم
          </Button>
        }
      />

      <div
        style={{
          display: "grid",
          gridTemplateColumns: "repeat(auto-fit, minmax(260px, 1fr))",
          gap: 14,
          marginTop: 12,
        }}
      >
        <Field label="أحدث إصدار منشور *">
          <input
            required
            dir="ltr"
            disabled={loading}
            placeholder="مثال: 2.3.0"
            value={values["Client.LatestVersion"] ?? ""}
            onChange={(e) => setValues((p) => ({ ...p, "Client.LatestVersion": e.target.value }))}
          />
        </Field>
        <Field label="الحد الأدنى الإجباري للإصدار *">
          <input
            required
            dir="ltr"
            disabled={loading}
            placeholder="مثال: 2.2.0"
            value={values["Client.MinSupportedVersion"] ?? ""}
            onChange={(e) =>
              setValues((p) => ({ ...p, "Client.MinSupportedVersion": e.target.value }))
            }
          />
        </Field>
        <Field label="مسار التحديثات على سيرفر IIS *">
          <input
            required
            dir="ltr"
            disabled={loading}
            placeholder="/updates أو https://tarasol.local/updates"
            value={values["Client.UpdatesPath"] ?? ""}
            onChange={(e) => setValues((p) => ({ ...p, "Client.UpdatesPath": e.target.value }))}
          />
        </Field>
        <Field label="فترة الفحص الدوري (بالدقائق) *">
          <input
            required
            type="number"
            min={5}
            max={1440}
            disabled={loading}
            value={values["Client.UpdateCheckIntervalMinutes"] ?? "60"}
            onChange={(e) =>
              setValues((p) => ({ ...p, "Client.UpdateCheckIntervalMinutes": e.target.value }))
            }
          />
        </Field>
      </div>

      <div style={{ marginTop: 14 }}>
        <Field label="ملخص التغييرات بالعربية (يظهر في نافذة التحديث للموظف)">
          <textarea
            rows={4}
            disabled={loading}
            placeholder="اكتب أبرز التحسينات أو الإصلاحات في هذا الإصدار..."
            value={values["Client.ReleaseNotesAr"] ?? ""}
            onChange={(e) => setValues((p) => ({ ...p, "Client.ReleaseNotesAr": e.target.value }))}
          />
        </Field>
      </div>

      <div
        style={{
          display: "flex",
          alignItems: "center",
          gap: 10,
          marginTop: 14,
          padding: 12,
          borderRadius: 8,
          background: "#FBF9F5",
          border: "1px solid #E5DEC9",
        }}
      >
        <Toggle
          checked={(values["Client.AllowDowngrade"] ?? "false").toLowerCase() === "true"}
          onChange={(val) =>
            setValues((p) => ({ ...p, "Client.AllowDowngrade": val ? "true" : "false" }))
          }
        />
        <div style={{ fontSize: 13 }}>
          <div style={{ fontWeight: 600, display: "flex", alignItems: "center", gap: 6 }}>
            <ShieldAlert size={14} /> السماح بالتراجع إلى إصدار أقدم (Rollback)
          </div>
          <div style={{ opacity: 0.75, marginTop: 2 }}>
            فعّل هذا الخيار مؤقتاً فقط عند تنفيذ الرجوع عبر سكربت `Publish-DesktopUpdate.ps1
            -RollbackTo`.
          </div>
        </div>
      </div>

      <div style={{ marginTop: 16 }}>
        <Button type="submit" disabled={loading}>
          <Save size={14} /> حفظ سياسة التحديثات
        </Button>
      </div>
    </form>
  );
}
