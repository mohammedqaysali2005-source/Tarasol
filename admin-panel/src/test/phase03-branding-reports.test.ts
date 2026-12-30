import { describe, expect, it } from "vitest";
import fs from "node:fs";
import path from "node:path";
import { createDefaultBranding, createEmptyAdminData } from "@/lib/governance";

describe("Phase 03 dynamic branding, letter studio & 28 reports customizer", () => {
  it("initializes AdminData with default AuthorityBranding and empty template/report catalogs", () => {
    const def = createDefaultBranding();
    expect(def.countryHeaderLine1).toBe("منظومة الإدارة الإلكترونية");
    expect(def.primaryColorHex).toBe("#0F4C4C");
    expect(def.accentGoldHex).toBe("#C9A65B");
    expect(def.logoUrl).toBe("/api/directory/branding/logo");

    const empty = createEmptyAdminData();
    expect(empty.branding.authorityShortNameAr).toBe("تراسل");
    expect(empty.letterTemplates).toEqual([]);
    expect(empty.labelTemplates).toEqual([]);
    expect(empty.reportConfigs).toEqual([]);
  });

  it("exposes dynamic branding, letters/labels CRUD and 28-report studio in Config.tsx & components", () => {
    const adminDir = path.resolve(process.cwd(), "src/components/admin");
    const configSrc = fs.readFileSync(path.join(adminDir, "Config.tsx"), "utf8");
    const brandingSrc = fs.readFileSync(path.join(adminDir, "BrandingStudio.tsx"), "utf8");
    const lettersSrc = fs.readFileSync(path.join(adminDir, "LettersAndLabelsStudio.tsx"), "utf8");
    const reportsSrc = fs.readFileSync(path.join(adminDir, "ReportsStudio.tsx"), "utf8");
    const overviewSrc = fs.readFileSync(path.join(adminDir, "Overview.tsx"), "utf8");
    const adminSyncSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/api/adminSync.ts"),
      "utf8",
    );

    expect(configSrc).toContain("الهوية والترويسة");
    expect(configSrc).toContain("الخطابات والملصقات");
    expect(configSrc).toContain("استوديو التقارير الـ 28");

    expect(brandingSrc).toContain("/api/admin/config/branding");
    expect(brandingSrc).toContain("/api/admin/config/branding/logo");
    expect(brandingSrc).toContain("/api/admin/config/branding/preview");
    expect(brandingSrc).toContain("/api/admin/config/branding/reset");

    expect(lettersSrc).toContain("/api/admin/config/letter-templates");
    expect(lettersSrc).toContain("/api/admin/config/label-templates");
    expect(lettersSrc).toContain("{{RegistryNumber}}");

    expect(reportsSrc).toContain("/api/admin/config/reports");
    expect(reportsSrc).toContain("columnsConfigJson");
    expect(reportsSrc).toContain("signOffBlocksJson");

    expect(overviewSrc).toContain("fetchOpsLoginActivity");
    expect(adminSyncSrc).toContain("/api/ops/login-activity?days=");
  });
});
