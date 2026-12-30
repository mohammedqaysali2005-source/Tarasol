import fs from "node:fs";
import path from "node:path";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fetchForensicTrace, fetchDlpPolicy, saveDlpPolicy } from "../api/adminSync";
import { clearAuthSession, saveAuthSession } from "../api/client";

describe("Phase 04 Forensic Trace, DLP Policy & Leak Lookup", () => {
  afterEach(() => {
    clearAuthSession();
    vi.restoreAllMocks();
  });

  it("Admin panel exposes DLP settings, user forensic badges, and forensic lookup UI", () => {
    const usersSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Users.tsx"),
      "utf8",
    );
    expect(usersSrc).toContain("forensicTraceCode");

    const brandingSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/BrandingStudio.tsx"),
      "utf8",
    );
    expect(brandingSrc).toContain("fetchDlpPolicy");
    expect(brandingSrc).toContain("saveDlpPolicy");

    const auditSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Audit.tsx"),
      "utf8",
    );
    expect(auditSrc).toContain("تقصّي رمز التسريب");
    expect(auditSrc).toContain("fetchForensicTrace");

    const syncSrc = fs.readFileSync(path.resolve(process.cwd(), "src/api/adminSync.ts"), "utf8");
    expect(syncSrc).toContain("/api/admin/config/dlp");
    expect(syncSrc).toContain("/api/audit/forensic-trace?code=");
  });

  it("fetchDlpPolicy, saveDlpPolicy and fetchForensicTrace parse backend payloads cleanly", async () => {
    saveAuthSession({
      accessToken: "token",
      refreshToken: "refresh",
      accessTokenExpiresAtUtc: "2026-12-18T00:00:00Z",
      refreshTokenExpiresAtUtc: "2026-12-19T00:00:00Z",
      user: {
        userId: "u1",
        employeeId: "e1",
        username: "admin",
        fullNameAr: "مسؤول",
        jobTitleAr: "مدير",
        departmentId: "d1",
        departmentNameAr: "تقنية المعلومات",
        roleCode: "ItSystemAdmin",
        roleNameAr: "مسؤول",
        isAdminApp: true,
        rlsScopeLevel: 4,
        clearanceLevel: 4,
        mustChangePassword: false,
        allowedHijriYears: [1448],
        effectivePermissions: [],
        serverUtcNow: "2026-12-17T00:00:00Z",
        serverHijriDate: "1448-07-08",
        forensicTraceCode: "TR-4K8M-7",
      },
    });

    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes("/api/admin/config/dlp")) {
          return new Response(
            JSON.stringify({
              watermarkMode: "TraceCodeOnly",
              gridTileOpacity: 0.14,
              watermarkGridDensity: "4x6",
              gridCols: 4,
              gridRows: 6,
            }),
            { status: 200, headers: { "Content-Type": "application/json" } },
          );
        }
        if (url.includes("/api/audit/forensic-trace")) {
          return new Response(
            JSON.stringify({
              query: "TR-4K8M-7",
              matchedUser: {
                userId: "u2",
                username: "officer.ali",
                fullNameAr: "علي محمد",
                employeeNumber: "EMP-100",
                departmentNameAr: "المساحة",
                jobTitleAr: "مهندس",
                forensicTraceCode: "TR-4K8M-7",
                isActive: true,
              },
              recentPrintLogs: [],
              recentAttachmentAccessLogs: [],
            }),
            { status: 200, headers: { "Content-Type": "application/json" } },
          );
        }
        return new Response("{}", { status: 404 });
      }),
    );

    const policy = await fetchDlpPolicy();
    expect(policy.watermarkGridDensity).toBe("4x6");

    const updated = await saveDlpPolicy({
      watermarkMode: "TraceCodeOnly",
      gridTileOpacity: 0.14,
      watermarkGridDensity: "4x6",
    });
    expect(updated.gridCols).toBe(4);

    const trace = await fetchForensicTrace("TR-4K8M-7");
    expect(trace.matchedUser?.username).toBe("officer.ali");
    expect(trace.matchedUser?.forensicTraceCode).toBe("TR-4K8M-7");
  });
});
