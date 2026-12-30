import { useEffect, useState, type ReactNode } from "react";
import { Link, useRouterState } from "@tanstack/react-router";
import {
  LayoutDashboard,
  UsersRound,
  ShieldCheck,
  Network,
  ClipboardCheck,
  Settings2,
  CalendarDays,
  ScrollText,
  Server,
  Search,
  Bell,
  ChevronsRight,
  Menu,
  LogOut,
  Command,
  CircleHelp,
  X,
  ArrowUpLeft,
  CheckCheck,
  Shield,
  ChevronDown,
  RefreshCw,
} from "lucide-react";
import { motion, MotionConfig } from "framer-motion";
import { BrandLockup, Emblem } from "../brand/Emblem";
import { Login } from "../admin/Login";
import { SetupWizard } from "../admin/SetupWizard";
import { Modal, Button, Badge } from "../admin/ui";
import { useAdmin } from "../../store/AdminStore";

export const navigation = [
  { path: "/", title: "نظرة عامة", icon: LayoutDashboard, code: "SCR-24" },
  {
    path: "/users",
    title: "المستخدمون والجلسات",
    icon: UsersRound,
    code: "SCR-25",
  },
  {
    path: "/permissions",
    title: "الصلاحيات والوصول",
    icon: ShieldCheck,
    code: "SCR-26",
  },
  {
    path: "/organization",
    title: "الهيكل الإداري",
    icon: Network,
    code: "SCR-27",
  },
  {
    path: "/approvals",
    title: "التفويضات والاعتمادات",
    icon: ClipboardCheck,
    code: "SCR-28",
  },
  {
    path: "/config",
    title: "الإعدادات والمرجعيات",
    icon: Settings2,
    code: "SCR-29",
  },
  {
    path: "/calendar",
    title: "السنوات والتقويم",
    icon: CalendarDays,
    code: "SCR-30",
  },
  {
    path: "/audit",
    title: "سجل التدقيق والدخول",
    icon: ScrollText,
    code: "SCR-31",
  },
  {
    path: "/operations",
    title: "الخادم والنسخ الاحتياطي",
    icon: Server,
    code: "SCR-32",
  },
] as const;

export function AdminShell({ children }: { children: ReactNode }) {
  const {
    ready,
    setupRequired,
    signedIn,
    signOut,
    data,
    healthy,
    currentUser,
    serverClockOffsetMs,
    serverHijriDate,
    refreshData,
    notify,
    branding,
  } = useAdmin();
  const path = useRouterState({ select: (s) => s.location.pathname });
  const [collapsed, setCollapsed] = useState(false);
  const [mobile, setMobile] = useState(false);
  const [command, setCommand] = useState(false);
  const [q, setQ] = useState("");
  const [notifications, setNotifications] = useState(false);
  const [read, setRead] = useState(false);
  const [help, setHelp] = useState(false);
  const [profile, setProfile] = useState(false);
  const [clockMs, setClockMs] = useState<number>(() => Date.now());

  useEffect(() => {
    setClockMs(Date.now() + serverClockOffsetMs);
    const t = setInterval(() => setClockMs(Date.now() + serverClockOffsetMs), 1000);
    const key = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key === "k") {
        e.preventDefault();
        setCommand((v) => !v);
      }
    };
    window.addEventListener("keydown", key);
    return () => {
      clearInterval(t);
      window.removeEventListener("keydown", key);
    };
  }, [serverClockOffsetMs]);

  useEffect(() => {
    setMobile(false);
  }, [path]);

  if (!ready) {
    return (
      <div className="initial-loading">
        <Emblem size={96} variant="plain" tone="gold" />
        <span style={{ fontFamily: "var(--font-heading)", color: "#e6c982", fontSize: 15 }}>
          نظام تراسل — نظام تراسل للمراسلات الإدارية
        </span>
      </div>
    );
  }
  if (!signedIn) {
    return (
      <MotionConfig reducedMotion="user">
        {setupRequired ? <SetupWizard /> : <Login />}
      </MotionConfig>
    );
  }

  const current = navigation.find((n) => n.path === path) ?? navigation[0];
  const serverNow = new Date(clockMs);
  const adminName = currentUser?.fullNameAr ?? "مسؤول تقنية المعلومات";
  const adminInitials = adminName
    .split(" ")
    .filter(Boolean)
    .slice(0, 2)
    .map((x) => x[0])
    .join(" ");

  return (
    <MotionConfig reducedMotion="user">
      <div className={`admin-app ${collapsed ? "sidebar-collapsed" : ""}`}>
        {mobile && (
          <button
            className="sidebar-scrim"
            onClick={() => setMobile(false)}
            aria-label="إغلاق القائمة"
          />
        )}
        <aside className={`sidebar ${mobile ? "mobile-open" : ""}`}>
          <div className="sidebar-brand">
            <BrandLockup compact tone="gold" subtitle="لوحة التحكم والإدارة المركزية" />
            <button
              className="mobile-close"
              aria-label="إغلاق القائمة"
              onClick={() => setMobile(false)}
            >
              <X size={20} />
            </button>
          </div>
          <div className="workspace-tag">
            <ShieldCheck size={14} />
            <span>لوحة تحكم تقنية المعلومات</span>
            <i />
          </div>
          <div className="nav-label">الحوكمة والإدارة</div>
          <nav>
            {navigation.map((n, i) => (
              <div key={n.path}>
                {i === 5 && <div className="nav-label nav-subheading">النظام والمراقبة</div>}
                <Link
                  to={n.path}
                  className={`nav-item ${path === n.path ? "active" : ""}`}
                  title={n.title}
                >
                  <n.icon size={19} />
                  <span>{n.title}</span>
                  {n.path === "/approvals" && (
                    <b>{data.approvals.filter((a) => a.status === "بانتظار الاعتماد").length}</b>
                  )}
                  {path === n.path && <motion.i layoutId="nav-active" className="active-mark" />}
                </Link>
              </div>
            ))}
          </nav>
          <div className="sidebar-bottom">
            <div className="secure-box">
              <div>
                <Shield size={18} />
                <strong>{healthy ? "بيئة إنتاجية آمنة" : "تحقق من الخادم"}</strong>
                <i />
              </div>
              <p>
                {healthy ? "اتصال مباشر بقاعدة بيانات SQL Server" : "بانتظار استجابة بوابة API"}
              </p>
              <small>نظام حوكمة مستقل</small>
            </div>
            <button
              className="collapse-control"
              onClick={() => setCollapsed(!collapsed)}
              aria-label={collapsed ? "توسيع القائمة" : "طي القائمة"}
            >
              <ChevronsRight size={18} />
              <span>طي القائمة الجانبية</span>
            </button>
            <div className="sidebar-version">
              <span>نظام تراسل</span>
              <b dir="ltr">v2.0.0</b>
            </div>
          </div>
        </aside>

        <div className="main-column">
          <header className="topbar">
            <div className="breadcrumb">
              <button
                className="mobile-menu"
                aria-label="فتح القائمة"
                onClick={() => setMobile(true)}
              >
                <Menu size={21} />
              </button>
              <span>لوحة التحكم</span>
              <ChevronDown size={13} className="breadcrumb-chevron" />
              <strong>{current.title}</strong>
            </div>
            <div className="topbar-tools">
              <button
                className="command-control"
                onClick={() => setCommand(true)}
                aria-label="البحث السريع"
              >
                <Search size={17} />
                <span>البحث السريع...</span>
                <kbd>Ctrl K</kbd>
              </button>
              <div className="tool-divider" />
              <button className="icon-button" aria-label="مساعدة" onClick={() => setHelp(true)}>
                <CircleHelp size={19} />
              </button>
              <button
                className="icon-button notification-button"
                aria-label="الإشعارات"
                onClick={() => setNotifications(true)}
              >
                <Bell size={19} />
                {!read && <i />}
              </button>
              <button
                className="profile-control"
                onClick={() => setProfile(true)}
                aria-label="حساب مسؤول النظام"
              >
                <div className="avatar">{adminInitials || "م ت"}</div>
                <div>
                  <strong>{adminName}</strong>
                  <small>{currentUser?.roleNameAr ?? "مسؤول نظام IT"}</small>
                </div>
                <ChevronDown size={14} />
              </button>
            </div>
          </header>

          <div className="server-bar">
            <div>
              <span className="live-dot" /> {healthy ? "اتصال حي بخادم تراسل" : "إعادة فحص الخادم"}{" "}
              <span className="server-id" dir="ltr">
                TARASOL-API
              </span>
            </div>
            <div>
              <CalendarDays size={13} />
              <span>{serverHijriDate} هـ</span>
              <i />
              <span dir="ltr">
                {serverNow.toISOString().slice(0, 10)} · {serverNow.toISOString().slice(11, 19)} UTC
              </span>
            </div>
          </div>

          <main className="page-content">{children}</main>

          <footer className="app-footer">
            <span>© ٢٠٢٦ {branding.authorityNameAr} · نظام تراسل</span>
            <span>
              <LockIcon /> بيئة حوكمة مستقلة — متصل بخادم تراسل المركزي
            </span>
          </footer>
        </div>
      </div>

      {command && (
        <Modal title="البحث السريع في لوحة التحكم" onClose={() => setCommand(false)}>
          <div className="search-field command-input">
            <Search size={18} />
            <input
              autoFocus
              aria-label="ابحث عن شاشة"
              placeholder="ابحث عن المستخدمين، الصلاحيات، النسخ الاحتياطي..."
              value={q}
              onChange={(e) => setQ(e.target.value)}
            />
            <Command size={18} />
          </div>
          <div className="command-results">
            {navigation
              .filter((n) => n.title.includes(q) || n.code.toLowerCase().includes(q.toLowerCase()))
              .map((n) => (
                <Link
                  to={n.path}
                  key={n.path}
                  onClick={() => {
                    setCommand(false);
                    setQ("");
                  }}
                >
                  <n.icon size={19} />
                  <span>{n.title}</span>
                  <small>{n.code}</small>
                  <ArrowUpLeft size={17} />
                </Link>
              ))}
          </div>
        </Modal>
      )}

      {notifications && (
        <Modal title="مركز الإشعارات الأمنية" drawer onClose={() => setNotifications(false)}>
          <Button
            secondary
            onClick={() => {
              setRead(true);
              notify("تم تحديد جميع الإشعارات كمقروءة");
            }}
          >
            <CheckCheck size={16} /> تحديد الكل كمقروء
          </Button>
          {data.logins
            .filter((a) => a.event !== "تسجيل دخول ناجح")
            .slice(0, 8)
            .map((a) => (
              <div className="notification-item" key={a.id}>
                <Shield size={20} />
                <div>
                  <strong>{a.event}</strong>
                  <p>
                    {a.user} · <span dir="ltr">{a.ip}</span>
                  </p>
                  <small dir="ltr">{a.time}</small>
                </div>
              </div>
            ))}
        </Modal>
      )}

      {profile && (
        <Modal title="حساب مسؤول النظام" onClose={() => setProfile(false)}>
          <div className="profile-detail">
            <div className="avatar large">{adminInitials || "م ت"}</div>
            <h2>{adminName}</h2>
            <p>
              {currentUser?.roleNameAr} · {currentUser?.departmentNameAr}
            </p>
            <Badge>جلسة إدارة نشطة ومحمية</Badge>
          </div>
          <div className="modal-actions">
            <Button
              secondary
              onClick={() => {
                setProfile(false);
                void refreshData();
                notify("تمت مزامنة البيانات الحية مع الخادم");
              }}
            >
              <RefreshCw size={16} /> مزامنة فورية
            </Button>
            <Button
              onClick={() => {
                setProfile(false);
                void signOut();
              }}
            >
              <LogOut size={16} /> تسجيل الخروج
            </Button>
          </div>
        </Modal>
      )}

      {help && (
        <Modal title="حول النظام ودليل لوحة التحكم" onClose={() => setHelp(false)}>
          <div className="help-content">
            <div style={{ display: "flex", alignItems: "center", gap: 14, marginBottom: 14 }}>
              <Emblem size={72} tone="color" />
              <div>
                <div style={{ fontSize: 11, color: "#9a7b3e", fontWeight: 600 }}>
                  منظومة الإدارة الإلكترونية والأرشفة
                </div>
                <strong style={{ fontSize: 15, color: "#0f4c4c" }}>
                  {branding.authorityNameAr || "نظام تراسل للمراسلات الإدارية"}
                </strong>
                <div style={{ fontSize: 11, color: "#4c6161" }}>
                  نظام تراسل — لوحة التحكم والإدارة المركزية (v2.0.0)
                </div>
              </div>
            </div>
            <Badge>بيئة حوكمة مستقلة — متصل بخادم تراسل</Badge>
            <h3 style={{ marginTop: 10 }}>حوكمة نظام تراسل لـ {branding.authorityNameAr}</h3>
            <p>
              تتيح هذه البوابة إدارة حسابات المستخدمين وصلاحيات الأدوار والهيكل الثلاثي والاعتماد
              الثنائي ومراقبة الأداء والنسخ الاحتياطي عبر API مركزي محمي.
            </p>
            <p>
              تعمل القواعد الصارمة على حماية آخر مسؤول نظام نشط (BR-09) ومنع الاعتماد الذاتي في
              Maker-Checker وسجل التدقيق Append-Only. تقرير RPT-28 متاح للتحميل المباشر بصيغة PDF
              وExcel من سجل التدقيق.
            </p>
          </div>
        </Modal>
      )}
    </MotionConfig>
  );
}

function LockIcon() {
  return <ShieldCheck size={12} />;
}
