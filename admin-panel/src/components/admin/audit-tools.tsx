import { LockKeyhole } from "lucide-react";
import { Modal, Badge, DualDate } from "./ui";
import type { Audit } from "../../lib/governance";

export function AuditInspector({ event, onClose }: { event: Audit; onClose: () => void }) {
  return (
    <Modal drawer title="فحص تفاصيل حدث التدقيق" onClose={onClose}>
      <Badge tone="neutral">
        <LockKeyhole size={12} /> سجل محصّن · Append-Only
      </Badge>
      <h2 style={{ marginTop: 20 }}>{event.event}</h2>
      <div className="detail-rows">
        <p>
          <span>المستخدم</span>
          <strong>{event.user}</strong>
        </p>
        <p>
          <span>المخطط / الجدول</span>
          <strong dir="ltr">{event.schema}</strong>
        </p>
        <p>
          <span>عنوان الاتصال</span>
          <strong dir="ltr">{event.ip}</strong>
        </p>
        <p>
          <span>توقيت الخادم</span>
          <DualDate value={event.time} />
        </p>
        <p>
          <span>معرّف الحدث</span>
          <strong dir="ltr">{event.rawId ?? `AUD-${String(event.id).padStart(5, "0")}`}</strong>
        </p>
      </div>
      <div className="json-diff">
        <div>
          <h3>القيم السابقة · OldValues</h3>
          <pre>{JSON.stringify(event.old, null, 2)}</pre>
        </div>
        <div>
          <h3>القيم الجديدة · NewValues</h3>
          <pre>{JSON.stringify(event.next, null, 2)}</pre>
        </div>
      </div>
      <div className="alert">
        <LockKeyhole size={17} /> لا يمكن تعديل أو حذف أحداث هذا السجل.
      </div>
    </Modal>
  );
}
