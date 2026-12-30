import { useEffect, useState } from "react";
import { getApiBaseUrl } from "../../api/client";
import { useOptionalBranding } from "../../store/AdminStore";

export type EmblemTone = "color" | "gold" | "white" | "teal";

const BRAND_LOGO_MAP: Record<EmblemTone, string> = {
  color: "/brand/Logo_Primary_Color_Transparent.png",
  gold: "/brand/Logo_Monochrome_Gold.png",
  white: "/brand/Logo_Monochrome_White.png",
  teal: "/brand/Logo_Monochrome_Teal.png",
};

export function resolveAuthorityDisplayName(authorityNameAr?: string): string {
  const trimmed = authorityNameAr?.trim();
  if (!trimmed) {
    return "نظام تراسل للمراسلات الإدارية";
  }
  return trimmed;
}

export function Emblem({
  size = 80,
  variant = "plaque",
  tone = "color",
  animated = false,
  useCustomOverride = true,
}: {
  size?: number;
  variant?: "plaque" | "plain" | "splash";
  tone?: EmblemTone;
  animated?: boolean;
  useCustomOverride?: boolean;
}) {
  const branding = useOptionalBranding();
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    setFailed(false);
  }, [branding.logoETag, tone]);

  const fallbackLogo = BRAND_LOGO_MAP[tone];
  const logoSrc =
    useCustomOverride && branding.hasCustomLogo && !failed
      ? `${getApiBaseUrl()}/api/directory/branding/logo?v=${encodeURIComponent(branding.logoETag)}`
      : fallbackLogo;

  return (
    <div
      className={`emblem ${variant} ${animated ? "assemble" : ""}`}
      style={{ width: size, height: size }}
    >
      <img
        src={logoSrc}
        width={size}
        height={size}
        alt={`شعار ${resolveAuthorityDisplayName(branding.authorityNameAr)}`}
        fetchPriority="high"
        onError={() => {
          if (useCustomOverride && branding.hasCustomLogo && !failed) {
            setFailed(true);
          }
        }}
      />
    </div>
  );
}

export function BrandLockup({
  compact = false,
  centered = false,
  tone = "color",
  subtitle = "نظام تراسل · لوحة التحكم والإدارة المركزية",
}: {
  compact?: boolean;
  centered?: boolean;
  tone?: EmblemTone;
  subtitle?: string;
}) {
  const branding = useOptionalBranding();
  const authorityName = resolveAuthorityDisplayName(branding.authorityNameAr);
  const headerLine1 = branding.countryHeaderLine1?.trim() || "";
  const headerLine2 = branding.ministryHeaderLineAr?.trim() || "";

  return (
    <div className={`brand-lockup ${compact ? "compact" : ""} ${centered ? "centered" : ""}`}>
      <Emblem
        size={compact ? 52 : 96}
        variant={tone === "gold" || tone === "white" ? "plain" : "plaque"}
        tone={tone}
      />
      <div className="brand-lockup-text">
        {headerLine1 && <span className="brand-line-country">{headerLine1}</span>}
        {headerLine2 && <span className="brand-line-ministry">{headerLine2}</span>}
        <strong className="brand-line-authority">{authorityName}</strong>
        <small className="brand-line-system">{subtitle}</small>
      </div>
    </div>
  );
}
