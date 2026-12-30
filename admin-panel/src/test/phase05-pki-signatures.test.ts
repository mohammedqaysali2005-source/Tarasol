import fs from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import { actions, rolePermission } from "../lib/governance";

describe("Phase 05 PKI Signatures, Official Stamps & Delegations Control", () => {
  it("supports Correspondence.Sign action index and restricts it to authorized roles", () => {
    expect(actions[5]).toBe("توقيع إلكتروني");
    expect(rolePermission("قيادة عليا", 1, 5)).toBe(true);
    expect(rolePermission("مدير إدارة", 1, 5)).toBe(true);
    expect(rolePermission("موظف قيد", 1, 5)).toBe(false);
    expect(rolePermission("مدير إدارة", 0, 5)).toBe(false);
  });

  it("exposes PKI signing admin UI across Config, Users, Approvals, and Permissions", () => {
    const configSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Config.tsx"),
      "utf8",
    );
    expect(configSrc).toContain("الأختام والشهادات");
    expect(configSrc).toContain("StampsAndCertsStudio");

    const studioSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/StampsAndCertsStudio.tsx"),
      "utf8",
    );
    expect(studioSrc).toContain("/api/admin/signatures/stamps");
    expect(studioSrc).toContain("/reset-pin");
    expect(studioSrc).toContain("/revoke");

    const usersSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Users.tsx"),
      "utf8",
    );
    expect(usersSrc).toContain("isSigningEnabled");
    expect(usersSrc).toContain("signingAuthorityLevel");
    expect(usersSrc).toContain("officialStampId");

    const approvalsSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Approvals.tsx"),
      "utf8",
    );
    expect(approvalsSrc).toContain("/api/admin/governance/delegations");
    expect(approvalsSrc).toContain("includesSigningAuthority");

    const syncSrc = fs.readFileSync(path.resolve(process.cwd(), "src/api/adminSync.ts"), "utf8");
    expect(syncSrc).toContain("/api/admin/signatures/stamps");
    expect(syncSrc).toContain("/api/admin/signatures/profiles");
    expect(syncSrc).toContain("/api/admin/governance/delegations");
  });
});
