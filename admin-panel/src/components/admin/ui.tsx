import { useEffect, useRef, type ReactNode } from "react";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { motion, useReducedMotion } from "framer-motion";
import { X, Search, ChevronLeft, ChevronRight, ArrowUpLeft, SlidersHorizontal } from "lucide-react";
import * as Dialog from "@radix-ui/react-dialog";
export function Button({
  children,
  onClick,
  secondary = false,
  disabled = false,
  type = "button",
  className = "",
}: {
  children: ReactNode;
  onClick?: () => void;
  secondary?: boolean;
  disabled?: boolean;
  type?: "button" | "submit";
  className?: string;
}) {
  return (
    <button
      type={type}
      disabled={disabled}
      onClick={onClick}
      className={`btn ${secondary ? "btn-secondary" : ""} ${className}`}
    >
      {children}
    </button>
  );
}
export function Badge({ children, tone = "success" }: { children: ReactNode; tone?: string }) {
  return <span className={`badge ${tone}`}>{children}</span>;
}
export function Modal({
  title,
  children,
  onClose,
  wide = false,
  drawer = false,
}: {
  title: string;
  children: ReactNode;
  onClose: () => void;
  wide?: boolean;
  drawer?: boolean;
}) {
  return (
    <Dialog.Root
      open
      onOpenChange={(v) => {
        if (!v) onClose();
      }}
    >
      <Dialog.Portal>
        <Dialog.Overlay className="modal-overlay" />
        <Dialog.Content
          className={`modal ${wide ? "wide" : ""} ${drawer ? "drawer" : ""}`}
          aria-describedby={undefined}
        >
          <div className="modal-title">
            <Dialog.Title>{title}</Dialog.Title>
            <Dialog.Close aria-label="إغلاق النافذة">
              <X size={20} />
            </Dialog.Close>
          </div>
          {children}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
export function PageHead({
  eyebrow,
  title,
  description,
  children,
}: {
  eyebrow: string;
  title: string;
  description: string;
  children?: ReactNode;
}) {
  return (
    <div className="page-head">
      <div>
        <div className="eyebrow">{eyebrow}</div>
        <h1>{title}</h1>
        <p>{description}</p>
      </div>
      <div className="head-actions">{children}</div>
    </div>
  );
}
export function Card({
  children,
  className = "",
  tilt = false,
}: {
  children: ReactNode;
  className?: string;
  tilt?: boolean;
}) {
  const reduced = useReducedMotion();
  const ref = useRef<HTMLDivElement>(null);
  return (
    <motion.div
      ref={ref}
      className={`card ${className}`}
      initial={{ opacity: 0, y: reduced ? 0 : 8 }}
      animate={{ opacity: 1, y: 0 }}
      transition={{ duration: reduced ? 0 : 0.3 }}
      onPointerMove={(e) => {
        if (tilt && !reduced) {
          const r = e.currentTarget.getBoundingClientRect();
          e.currentTarget.style.transform = `perspective(1000px) rotateX(${(-(e.clientY - r.top - r.height / 2) / r.height) * 6}deg) rotateY(${((e.clientX - r.left - r.width / 2) / r.width) * 6}deg)`;
        }
      }}
      onPointerLeave={(e) => {
        if (tilt) e.currentTarget.style.transform = "";
      }}
    >
      {children}
    </motion.div>
  );
}
export function CardTitle({
  title,
  subtitle,
  children,
}: {
  title: string;
  subtitle?: string;
  children?: ReactNode;
}) {
  return (
    <div className="card-title">
      <div>
        <h2>{title}</h2>
        {subtitle && <p>{subtitle}</p>}
      </div>
      {children}
    </div>
  );
}
export function useFilters() {
  const s = useSearch({ strict: false });
  const nav = useNavigate();
  const set = (
    key: "q" | "filter" | "page" | "tab" | "range" | "selected",
    value: string | number,
  ) =>
    void nav({
      to: ".",
      search: (prev) => ({
        ...prev,
        [key]: value,
        ...(key === "q" || key === "filter" ? { page: 1 } : {}),
      }),
    });
  return {
    q: s.q ?? "",
    filter: s.filter ?? "",
    page: Math.max(1, s.page ?? 1),
    tab: s.tab ?? "",
    range: s.range ?? "7",
    selected: s.selected ?? "",
    set,
  };
}
export function FilterBar({
  placeholder = "البحث في السجلات...",
  options = [],
  children,
}: {
  placeholder?: string;
  options?: string[];
  children?: ReactNode;
}) {
  const { q, filter, set } = useFilters();
  return (
    <div className="filterbar">
      <div className="search-field">
        <Search size={17} />
        <input
          aria-label={placeholder}
          placeholder={placeholder}
          value={q}
          onChange={(e) => set("q", e.target.value)}
        />
      </div>
      {options.length > 0 && (
        <div className="filter-select">
          <SlidersHorizontal size={16} />
          <span style={{ fontSize: 12, color: "var(--muted-foreground)", whiteSpace: "nowrap" }}>
            تصفية:
          </span>
          <select
            aria-label="تصفية السجلات"
            value={filter}
            onChange={(e) => set("filter", e.target.value)}
          >
            <option value="">جميع الحالات</option>
            {options.map((o) => (
              <option key={o}>{o}</option>
            ))}
          </select>
        </div>
      )}
      {children}
    </div>
  );
}
export function Pagination({ count, size = 7 }: { count: number; size?: number }) {
  const { page, set } = useFilters();
  const total = Math.max(1, Math.ceil(count / size));
  const current = Math.min(page, total);
  return (
    <div className="pagination">
      <span>
        عرض {count ? (current - 1) * size + 1 : 0}–{Math.min(current * size, count)} من {count} سجل
      </span>
      <div>
        <button
          aria-label="الصفحة السابقة"
          disabled={current === 1}
          onClick={() => set("page", current - 1)}
        >
          <ChevronRight size={16} />
        </button>
        {Array.from({ length: total }, (_, i) => (
          <button
            key={i}
            className={current === i + 1 ? "active" : ""}
            aria-label={`الصفحة ${i + 1}`}
            onClick={() => set("page", i + 1)}
          >
            {i + 1}
          </button>
        ))}
        <button
          aria-label="الصفحة التالية"
          disabled={current === total}
          onClick={() => set("page", current + 1)}
        >
          <ChevronLeft size={16} />
        </button>
      </div>
    </div>
  );
}
export function Tabs({ items, defaultTab }: { items: string[]; defaultTab?: string }) {
  const { tab, set } = useFilters();
  const active = items.includes(tab) ? tab : (defaultTab ?? items[0]);
  return (
    <div className="tabs" role="tablist">
      {items.map((t) => (
        <button
          role="tab"
          aria-selected={active === t}
          key={t}
          className={active === t ? "active" : ""}
          onClick={() => set("tab", t)}
        >
          {t}
          {active === t && <motion.div className="tab-indicator" layoutId="tab-active" />}
        </button>
      ))}
    </div>
  );
}
export function Empty() {
  return <div className="empty">لا توجد سجلات تطابق معايير البحث.</div>;
}
export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="field">
      <span>{label}</span>
      {children}
    </label>
  );
}
export function Toggle({
  checked,
  onChange,
  label,
}: {
  checked: boolean;
  onChange: (v: boolean) => void;
  label: string;
}) {
  return (
    <button
      className={`toggle ${checked ? "on" : ""}`}
      type="button"
      role="switch"
      aria-label={label}
      aria-checked={checked}
      onClick={() => onChange(!checked)}
    >
      <span />
    </button>
  );
}
export function ArrowLink({ children, onClick }: { children: ReactNode; onClick: () => void }) {
  return (
    <button className="text-link" onClick={onClick}>
      {children}
      <ArrowUpLeft size={16} />
    </button>
  );
}
export function downloadCsv(rows: Record<string, unknown>[], filename = "tarassul-export.csv") {
  const keys = Object.keys(rows[0] ?? {});
  const cell = (v: unknown) => {
    let s = typeof v === "object" ? JSON.stringify(v) : String(v ?? "");
    if (/^[\s\t\r]*[=+\-@]/.test(s)) s = "'" + s;
    return '"' + s.replaceAll('"', '""') + '"';
  };
  const csv =
    "\uFEFF" +
    [keys.map(cell).join(","), ...rows.map((r) => keys.map((k) => cell(r[k])).join(","))].join(
      "\r\n",
    );
  const url = URL.createObjectURL(new Blob([csv], { type: "text/csv;charset=utf-8" }));
  const a = document.createElement("a");
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 30000);
}
export function DualDate({ value }: { value: string }) {
  const d = new Date(value.replace(" ", "T"));
  return (
    <span className="dual-date">
      <b dir="ltr">{value.slice(0, 16)}</b>
      <small>
        {Number.isNaN(d.getTime())
          ? "١٤٤٨ هـ"
          : new Intl.DateTimeFormat("ar-u-ca-islamic", {
              day: "numeric",
              month: "long",
              year: "numeric",
              timeZone: "UTC",
            }).format(d)}
      </small>
    </span>
  );
}
