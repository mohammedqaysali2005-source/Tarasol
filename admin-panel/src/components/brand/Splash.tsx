import { useEffect, useRef } from "react";
import { motion, useReducedMotion } from "framer-motion";
import { useOptionalBranding } from "../../store/AdminStore";
import { Emblem, resolveAuthorityDisplayName } from "./Emblem";

const DEFAULT_SPLASH_DURATION_MS = 2200;

export function Splash({ onExit }: { onExit: () => void }) {
  const branding = useOptionalBranding();
  const reduced = useReducedMotion();
  const exitedRef = useRef(false);

  const authorityName = resolveAuthorityDisplayName(branding.authorityNameAr);
  const headerLine1 = branding.countryHeaderLine1?.trim() || "";
  const headerLine2 = branding.ministryHeaderLineAr?.trim() || "";
  const targetDurationMs = reduced ? 600 : DEFAULT_SPLASH_DURATION_MS;

  const finishOnce = () => {
    if (exitedRef.current) return;
    exitedRef.current = true;
    onExit();
  };

  useEffect(() => {
    const timer = window.setTimeout(finishOnce, targetDurationMs);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [targetDurationMs]);

  return (
    <motion.div
      className="splash"
      initial={{ opacity: 1 }}
      exit={{ opacity: 0, scale: 1.02 }}
      transition={{ duration: 0.45, ease: "easeInOut" }}
      role="dialog"
      aria-label="شاشة بداية نظام تراسل"
    >
      <div className="splash-corner-frame" aria-hidden="true" />
      <div className="splash-glow" aria-hidden="true" />

      <button
        type="button"
        className="splash-skip"
        onClick={finishOnce}
        aria-label="تخطي شاشة البداية"
      >
        تخطي ←
      </button>

      <div className="splash-stage">
        <motion.div
          className="splash-video-wrap is-alpha"
          initial={{ opacity: 0, scale: 0.9 }}
          animate={{ opacity: 1, scale: 1 }}
          transition={{ duration: 0.6, ease: "easeOut" }}
        >
          <Emblem size={184} variant="splash" tone="gold" animated />
        </motion.div>

        <div className="splash-hierarchy">
          {headerLine1 && (
            <motion.span
              className="splash-country"
              initial={{ opacity: 0, y: 12 }}
              animate={{ opacity: 1, y: 0 }}
              transition={{ duration: 0.45, delay: reduced ? 0 : 0.2 }}
            >
              {headerLine1}
            </motion.span>
          )}
          {headerLine2 && (
            <motion.span
              className="splash-ministry"
              initial={{ opacity: 0, y: 12 }}
              animate={{ opacity: 1, y: 0 }}
              transition={{ duration: 0.45, delay: reduced ? 0 : 0.35 }}
            >
              {headerLine2}
            </motion.span>
          )}
          <motion.h1
            className="splash-authority"
            initial={{ opacity: 0, y: 12 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.5, delay: reduced ? 0 : 0.48 }}
          >
            {authorityName}
          </motion.h1>
          <motion.div
            className="splash-divider"
            initial={{ scaleX: 0, opacity: 0 }}
            animate={{ scaleX: 1, opacity: 1 }}
            transition={{ duration: 0.55, delay: reduced ? 0 : 0.62 }}
          />
          <motion.p
            className="splash-system"
            initial={{ opacity: 0, y: 10 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.45, delay: reduced ? 0 : 0.74 }}
          >
            نظام تراسل · لوحة التحكم والإدارة المركزية
          </motion.p>
        </div>
      </div>

      <div className="splash-loading" aria-live="polite">
        <div className="splash-progress-track">
          <motion.i
            initial={{ scaleX: 0 }}
            animate={{ scaleX: 1 }}
            transition={{ duration: targetDurationMs / 1000, ease: "easeInOut" }}
          />
        </div>
        <p>جارٍ تهيئة بيئة العمل والتحقق من الجلسة...</p>
      </div>

      <footer>منظومة مراسلات إلكترونية موحدة · حوكمة رقمية آمنة</footer>
    </motion.div>
  );
}
