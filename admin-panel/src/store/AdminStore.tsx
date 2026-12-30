import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from "react";
import {
  apiFetch,
  ApiError,
  clearAuthSession,
  downloadReportFile,
  getAuthSession,
  loadRuntimeConfig,
  loginAdminWeb,
  logoutAdminWeb,
  onAuthCleared,
  updateProfileSession,
  type CurrentUserProfileDto,
} from "../api/client";
import {
  fetchFullAdminSnapshot,
  fetchPublicBranding,
  type OpsSummaryPayload,
} from "../api/adminSync";
import { startAdminRealtime, stopAdminRealtime } from "../api/realtime";
import {
  createDefaultBranding,
  createEmptyAdminData,
  type AdminData,
  type AuthorityBranding,
} from "../lib/governance";

interface Context {
  data: AdminData;
  branding: AuthorityBranding;
  ops: OpsSummaryPayload | null;
  healthy: boolean;
  ready: boolean;
  setupRequired: boolean;
  signedIn: boolean;
  mustChangePassword: boolean;
  currentUser: CurrentUserProfileDto | null;
  serverClockOffsetMs: number;
  serverHijriDate: string;
  refreshSetupStatus: () => Promise<boolean>;
  refreshBranding: () => Promise<void>;
  signIn: (username: string, password: string) => Promise<void>;
  completePasswordChange: (currentPassword: string, newPassword: string) => Promise<void>;
  signOut: () => Promise<void>;
  refreshData: () => Promise<void>;
  executeApi: (task: () => Promise<unknown>, successLabel: string) => Promise<boolean>;
  downloadRpt28: (format: 1 | 2) => Promise<void>;
  downloadReport: (reportCode: string, format: 1 | 2) => Promise<void>;
  notice: string;
  notify: (s: string) => void;
}

const Store = createContext<Context | null>(null);

export function AdminProvider({ children }: { children: ReactNode }) {
  const [data, setData] = useState<AdminData>(createEmptyAdminData);
  const [branding, setBranding] = useState<AuthorityBranding>(createDefaultBranding);
  const [ops, setOps] = useState<OpsSummaryPayload | null>(null);
  const [healthy, setHealthy] = useState(true);
  const [ready, setReady] = useState(false);
  const [setupRequired, setSetupRequired] = useState(false);
  const [signedIn, setSignedIn] = useState(false);
  const [mustChangePassword, setMustChangePassword] = useState(false);
  const [currentUser, setCurrentUser] = useState<CurrentUserProfileDto | null>(null);
  const [serverClockOffsetMs, setServerClockOffsetMs] = useState(0);
  const [serverHijriDate, setServerHijriDate] = useState("1448-01-01");
  const [notice, notify] = useState("");
  const loadingRef = useRef(false);

  const syncClock = useCallback((user?: CurrentUserProfileDto | null) => {
    if (!user) return;
    if (user.serverUtcNow) {
      const serverMs = new Date(user.serverUtcNow).getTime();
      if (!Number.isNaN(serverMs)) {
        setServerClockOffsetMs(serverMs - Date.now());
      }
    }
    if (user.serverHijriDate) {
      setServerHijriDate(user.serverHijriDate);
    }
  }, []);

  const refreshData = useCallback(async () => {
    if (!getAuthSession()?.accessToken || loadingRef.current) return;
    loadingRef.current = true;
    try {
      const snap = await fetchFullAdminSnapshot();
      setData(snap.data);
      setBranding(snap.data.branding);
      setOps(snap.ops);
      setHealthy(snap.healthy);
    } finally {
      loadingRef.current = false;
    }
  }, []);

  const refreshBranding = useCallback(async () => {
    const b = await fetchPublicBranding();
    setBranding(b);
    setData((prev) => ({ ...prev, branding: b }));
  }, []);

  const signOut = useCallback(async () => {
    await stopAdminRealtime();
    await logoutAdminWeb();
    setSignedIn(false);
    setMustChangePassword(false);
    setCurrentUser(null);
    setData((prev) => ({ ...createEmptyAdminData(), branding: prev.branding }));
  }, []);

  const connectRealtime = useCallback(() => {
    void startAdminRealtime({
      onSecurityAlert: () => {
        notify("تنبيه أمني فوري وارد من الخادم المركزي");
        void refreshData();
      },
      onBrandingUpdated: () => {
        void refreshBranding();
        void refreshData();
      },
      onSessionRevoked: () => {
        notify("تم إنهاء جلستك عن بُعد من قِبل مسؤول النظام");
        clearAuthSession();
        setSignedIn(false);
        setCurrentUser(null);
      },
    });
  }, [refreshBranding, refreshData]);

  const refreshSetupStatus = useCallback(async (): Promise<boolean> => {
    try {
      const st = await apiFetch<{
        isInitialized: boolean;
        serverUtcNow?: string;
        todayHijriDate?: string;
      }>("/api/setup/status");
      const reqSetup = st.isInitialized === false;
      setSetupRequired(reqSetup);
      if (st.todayHijriDate) setServerHijriDate(st.todayHijriDate);
      if (st.serverUtcNow) {
        const ms = new Date(st.serverUtcNow).getTime();
        if (!Number.isNaN(ms)) setServerClockOffsetMs(ms - Date.now());
      }
      return reqSetup;
    } catch {
      setSetupRequired(false);
      return false;
    }
  }, []);

  useEffect(() => {
    if (typeof document === "undefined") return;
    const root = document.documentElement;
    if (/^#[0-9A-Fa-f]{6}$/.test(branding.primaryColorHex)) {
      root.style.setProperty("--primary", branding.primaryColorHex);
      root.style.setProperty("--chart-1", branding.primaryColorHex);
    }
    if (/^#[0-9A-Fa-f]{6}$/.test(branding.deepColorHex)) {
      root.style.setProperty("--primary-hover", branding.deepColorHex);
      root.style.setProperty("--sidebar", branding.deepColorHex);
    }
    if (/^#[0-9A-Fa-f]{6}$/.test(branding.accentGoldHex)) {
      root.style.setProperty("--gold", branding.accentGoldHex);
      root.style.setProperty("--gold-bright", branding.accentGoldHex);
      root.style.setProperty("--chart-2", branding.accentGoldHex);
    }
  }, [branding]);

  useEffect(() => {
    return onAuthCleared(() => {
      setSignedIn(false);
      setCurrentUser(null);
      setMustChangePassword(false);
      void stopAdminRealtime();
    });
  }, []);

  useEffect(() => {
    const existing = getAuthSession();
    void (async () => {
      await loadRuntimeConfig();
      await refreshBranding();
      const needsSetup = await refreshSetupStatus();
      if (!needsSetup && existing?.accessToken && existing.user?.isAdminApp) {
        try {
          const verified = await apiFetch<CurrentUserProfileDto>("/api/auth/me");
          if (verified?.isAdminApp) {
            updateProfileSession(verified);
            setCurrentUser(verified);
            setMustChangePassword(Boolean(verified.mustChangePassword));
            syncClock(verified);
            setSignedIn(!verified.mustChangePassword);
            void refreshData().then(() => {
              connectRealtime();
            });
          } else {
            clearAuthSession();
          }
        } catch {
          clearAuthSession();
        }
      }
      setReady(true);
    })();
    return () => {
      void stopAdminRealtime();
    };
  }, [connectRealtime, refreshBranding, refreshData, refreshSetupStatus, syncClock]);

  useEffect(() => {
    if (!notice) return;
    const t = setTimeout(() => notify(""), 5000);
    return () => clearTimeout(t);
  }, [notice]);

  const signIn = useCallback(
    async (username: string, password: string) => {
      const resp = await loginAdminWeb(username, password);
      setCurrentUser(resp.user);
      syncClock(resp.user);
      if (resp.user.mustChangePassword) {
        setMustChangePassword(true);
        setSignedIn(false);
        return;
      }
      setMustChangePassword(false);
      setSignedIn(true);
      await refreshData();
      connectRealtime();
      notify(`مرحبًا ${resp.user.fullNameAr ?? username} — تم الاتصال بخادم تراسل`);
    },
    [connectRealtime, refreshData, syncClock],
  );

  const completePasswordChange = useCallback(
    async (currentPassword: string, newPassword: string) => {
      await apiFetch("/api/auth/change-password", {
        method: "POST",
        body: JSON.stringify({ currentPassword, newPassword }),
      });
      const me = await apiFetch<CurrentUserProfileDto>("/api/auth/me");
      updateProfileSession(me);
      setCurrentUser(me);
      setMustChangePassword(false);
      setSignedIn(true);
      await refreshData();
      connectRealtime();
      notify("تم تحديث كلمة المرور وتفعيل جلسة الإدارة");
    },
    [connectRealtime, refreshData],
  );

  const executeApi = useCallback(
    async (task: () => Promise<unknown>, successLabel: string): Promise<boolean> => {
      try {
        await task();
        await refreshData();
        notify(`${successLabel} — تم الحفظ في الخادم`);
        return true;
      } catch (err) {
        const msg =
          err instanceof ApiError
            ? err.message
            : err instanceof Error
              ? err.message
              : "تعذر تنفيذ العملية";
        notify(msg);
        return false;
      }
    },
    [refreshData],
  );

  const downloadReport = useCallback(async (reportCode: string, format: 1 | 2) => {
    try {
      const { blob, fileName } = await downloadReportFile(reportCode, format);
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = fileName;
      document.body.appendChild(a);
      a.click();
      a.remove();
      URL.revokeObjectURL(url);
      notify(`تم تنزيل التقرير ${reportCode} (${fileName})`);
    } catch (err) {
      const msg = err instanceof Error ? err.message : "تعذر توليد التقرير من الخادم";
      notify(msg);
    }
  }, []);

  const downloadRpt28 = useCallback(
    async (format: 1 | 2) => downloadReport("RPT-28", format),
    [downloadReport],
  );

  return (
    <Store.Provider
      value={{
        data,
        branding,
        ops,
        healthy,
        ready,
        setupRequired,
        signedIn,
        mustChangePassword,
        currentUser,
        serverClockOffsetMs,
        serverHijriDate,
        refreshSetupStatus,
        refreshBranding,
        signIn,
        completePasswordChange,
        signOut,
        refreshData,
        executeApi,
        downloadRpt28,
        downloadReport,
        notice,
        notify,
      }}
    >
      {children}
      {notice && (
        <div className="toast" role="status">
          ✓ {notice}
          <button aria-label="إغلاق الإشعار" onClick={() => notify("")}>
            ×
          </button>
        </div>
      )}
    </Store.Provider>
  );
}

export function useAdmin() {
  const s = useContext(Store);
  if (!s) throw new Error("AdminProvider required");
  return s;
}

export function useOptionalBranding(): AuthorityBranding {
  const s = useContext(Store);
  return s?.branding ?? createDefaultBranding();
}
