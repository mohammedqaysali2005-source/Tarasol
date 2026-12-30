import { useEffect, useState, useCallback } from "react";
import { AnimatePresence, motion } from "framer-motion";
import { Eye, EyeOff, LockKeyhole, UserRound, ArrowLeft, ShieldCheck } from "lucide-react";
import { BrandLockup, resolveAuthorityDisplayName } from "../brand/Emblem";
import { Splash } from "../brand/Splash";
import { useAdmin } from "../../store/AdminStore";
import { ApiError } from "../../api/client";
import { evaluatePasswordStrength } from "../../lib/governance";

export function Login() {
  const { branding, signIn, signOut, completePasswordChange, mustChangePassword } = useAdmin();
  const [splash, setSplash] = useState(false);
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [visible, setVisible] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [remaining, setRemaining] = useState(0);

  useEffect(() => {
    const forceSplash =
      typeof window !== "undefined" &&
      new URLSearchParams(window.location.search).get("splash") === "1";
    setSplash(forceSplash || sessionStorage.getItem("tarasol-admin-splash") !== "seen");
  }, []);

  useEffect(() => {
    if (remaining <= 0) return;
    const t = setInterval(() => setRemaining((r) => Math.max(0, r - 1)), 1000);
    return () => clearInterval(t);
  }, [remaining]);

  const exit = useCallback(() => {
    sessionStorage.setItem("tarasol-admin-splash", "seen");
    setSplash(false);
  }, []);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (remaining > 0 || busy) return;
    setError("");
    setBusy(true);
    try {
      await signIn(username, password);
    } catch (err) {
      if (err instanceof ApiError) {
        if (err.status === 423 && err.retryAfterSeconds) {
          setRemaining(err.retryAfterSeconds);
        }
        setError(err.message);
      } else {
        setError("تعذر الاتصال بخادم تراسل المركزي.");
      }
    } finally {
      setBusy(false);
    }
  };

  const submitPasswordChange = async (e: React.FormEvent) => {
    e.preventDefault();
    if (newPassword !== confirmPassword) {
      setError("تأكيد كلمة المرور الجديدة غير متطابق.");
      return;
    }
    if (!evaluatePasswordStrength(newPassword)) {
      setError("يجب أن لا تقل كلمة المرور عن 6 خانات.");
      return;
    }
    setError("");
    setBusy(true);
    try {
      await completePasswordChange(password, newPassword);
    } catch (err) {
      setError(err instanceof Error ? err.message : "تعذر تحديث كلمة المرور.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="login-page">
      <AnimatePresence>{splash && <Splash onExit={exit} />}</AnimatePresence>
      <div className="login-grid" aria-hidden="true" />
      <div className="login-ambient-glow" aria-hidden="true" />
      <motion.div
        className="login-card"
        initial={{ opacity: 0, y: 15 }}
        animate={{ opacity: 1, y: 0 }}
        transition={{ duration: 0.45 }}
      >
        <BrandLockup centered />
        <div className="login-heading">
          <span className="eyebrow">بوابة الإدارة المستقلة</span>
          <h1>{mustChangePassword ? "تعيين كلمة المرور" : "مرحبًا بعودتك"}</h1>
          <p>
            {mustChangePassword
              ? "مطلوب تحديث كلمة المرور عند الدخول الأول (BR-01)"
              : "دخول آمن إلى بيئة الحوكمة والمراقبة"}
          </p>
        </div>

        {!mustChangePassword ? (
          <form onSubmit={submit}>
            <label className="field">
              <span>اسم المستخدم</span>
              <div className="input-icon">
                <UserRound size={18} />
                <input
                  autoComplete="username"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder="أدخل اسم المستخدم"
                  required
                />
              </div>
            </label>
            <label className="field">
              <span>كلمة المرور</span>
              <div className="input-icon">
                <LockKeyhole size={18} />
                <input
                  type={visible ? "text" : "password"}
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="أدخل كلمة المرور"
                  required
                />
                <button
                  type="button"
                  aria-label={visible ? "إخفاء كلمة المرور" : "إظهار كلمة المرور"}
                  onClick={() => setVisible(!visible)}
                >
                  {visible ? <EyeOff size={18} /> : <Eye size={18} />}
                </button>
              </div>
            </label>
            {error && (
              <div role="alert" className="alert danger">
                {remaining > 0
                  ? `${error} · ${Math.floor(remaining / 60)}:${String(remaining % 60).padStart(2, "0")}`
                  : error}
              </div>
            )}
            <button className="btn login-submit" disabled={remaining > 0 || busy}>
              {busy ? "جاري التحقق..." : "تسجيل الدخول"} <ArrowLeft size={18} />
            </button>
          </form>
        ) : (
          <form onSubmit={submitPasswordChange}>
            <label className="field">
              <span>كلمة المرور الجديدة (6 خانات على الأقل)</span>
              <div className="input-icon">
                <LockKeyhole size={18} />
                <input
                  type="password"
                  autoComplete="new-password"
                  minLength={6}
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  placeholder="6 خانات على الأقل (حروف أو أرقام أو خليط)"
                  required
                />
              </div>
            </label>
            <label className="field">
              <span>تأكيد كلمة المرور الجديدة</span>
              <div className="input-icon">
                <LockKeyhole size={18} />
                <input
                  type="password"
                  autoComplete="new-password"
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  placeholder="إعادة إدخال كلمة المرور"
                  required
                />
              </div>
            </label>
            {newPassword.length > 0 && (
              <div
                style={{
                  fontSize: 12,
                  marginBottom: 10,
                  color: evaluatePasswordStrength(newPassword)
                    ? "var(--primary, #114b43)"
                    : "#b45309",
                }}
              >
                {evaluatePasswordStrength(newPassword)
                  ? "✓ كلمة المرور مطابقة للسياسة (6 خانات على الأقل)"
                  : "يجب أن لا تقل كلمة المرور عن 6 خانات."}
              </div>
            )}
            {error && (
              <div role="alert" className="alert danger">
                {error}
              </div>
            )}
            <button className="btn login-submit" disabled={busy}>
              اعتماد كلمة المرور والمتابعة <ArrowLeft size={18} />
            </button>
            <button
              type="button"
              className="btn secondary"
              style={{ width: "100%", marginTop: 8 }}
              disabled={busy}
              onClick={() => void signOut()}
            >
              تسجيل الخروج
            </button>
          </form>
        )}

        <div className="login-security">
          <ShieldCheck size={17} /> مخصصة لمسؤولي إدارة تقنية المعلومات فقط
        </div>
      </motion.div>
      <footer>
        <span>{resolveAuthorityDisplayName(branding.authorityNameAr)}</span>
        <small>نظام تراسل — لوحة التحكم والإدارة المركزية · متصل بخادم تراسل المركزي</small>
      </footer>
    </div>
  );
}
