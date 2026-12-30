import { describe, it, expect, vi, beforeEach } from "vitest";
import { roles, permissionTabs } from "../lib/governance";
import { fetchFullAdminSnapshot } from "../api/adminSync";
import { saveAuthSession, clearAuthSession } from "../api/client";

describe("Phase 01 admin-panel parity (H-02)", () => {
  beforeEach(() => {
    clearAuthSession();
    vi.restoreAllMocks();
    saveAuthSession({
      accessToken: "admin-jwt",
      refreshToken: "admin-ref",
      accessTokenExpiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      refreshTokenExpiresAtUtc: new Date(Date.now() + 3600_000).toISOString(),
      user: {
        userId: "u-admin",
        employeeId: "e-admin",
        username: "admin.sys1",
        fullNameAr: "مسؤول النظام",
        jobTitleAr: "مدير نظام",
        departmentId: "d1",
        departmentNameAr: "تقنية المعلومات",
        roleCode: "ItSystemAdmin",
        roleNameAr: "مسؤول نظام IT",
        isAdminApp: true,
        rlsScopeLevel: 4,
        clearanceLevel: 4,
        mustChangePassword: false,
        allowedHijriYears: [1448],
        effectivePermissions: [],
        serverUtcNow: "2026-12-17T00:00:00Z",
        serverHijriDate: "1448-07-08",
      },
    });
  });

  it("uses AuditReviewer and DirectoryAndLookups in role & permission metadata", () => {
    expect(roles).toContain("مراقب تدقيق");
    expect(roles).not.toContain("موظف مختص");
    expect(permissionTabs[5]).toBe("الدليل والجهات");
  });

  it("fetches exact backend DTO shapes, inboxEligibleOnly=false, real sessions, overrides, year access, and login stats", async () => {
    const requestedUrls: string[] = [];
    const userId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    const empId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    const roleId = "cccccccc-cccc-cccc-cccc-cccccccccccc";
    const permId = "dddddddd-dddd-dddd-dddd-dddddddddddd";
    const deptId = "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee";

    const json = (payload: unknown) =>
      new Response(JSON.stringify(payload), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });

    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        requestedUrls.push(url);

        if (url.endsWith("/api/admin/governance/departments")) {
          return json([{ id: deptId, code: "DEP-IT", nameAr: "تقنية المعلومات", sections: [] }]);
        }
        if (url.endsWith("/api/admin/employees")) {
          return new Response(null, { status: 404 });
        }
        if (url.includes("/api/directory/employees?inboxEligibleOnly=false")) {
          return json([
            {
              id: empId,
              employeeNumber: "EMP-0001",
              fullNameAr: "أحمد العلي",
              jobTitleAr: "مسؤول نظام",
              departmentId: deptId,
              sectionId: null,
            },
          ]);
        }
        if (url.endsWith("/api/admin/users")) {
          return json([
            {
              id: userId,
              employeeId: empId,
              username: "admin.sys1",
              fullNameAr: "أحمد العلي",
              departmentId: deptId,
              roleTemplateId: roleId,
              roleCode: "AuditReviewer",
              roleNameAr: "مراقب تدقيق",
              rlsScopeLevel: 4,
              maxClearanceLevel: 3,
              isAdminAppAllowed: false,
              isActive: true,
              mustChangePassword: false,
              excludeFromInboxes: true,
              failedLoginAttempts: 0,
            },
          ]);
        }
        if (url.endsWith("/api/admin/roles")) {
          return json([
            {
              id: roleId,
              code: "AuditReviewer",
              nameAr: "مراقب تدقيق",
              grantedPermissionCodes: ["Inbox.Read"],
            },
          ]);
        }
        if (url.endsWith("/api/admin/roles/permissions")) {
          return json([
            { id: permId, code: "Directory.Create", tab: 5, action: 1, nameAr: "إنشاء" },
          ]);
        }
        if (url.endsWith("/api/admin/config/sla-policies")) {
          return json([{ id: "sla-1", priority: 3, targetResponseWorkdays: 2 }]);
        }
        if (url.includes("/api/audit/login-logs")) {
          return json({
            items: [
              {
                id: "log-1",
                usernameAttempted: "admin.sys1",
                succeeded: true,
                ipAddress: "10.0.0.5",
                occurredAtUtc: "2026-12-17T08:00:00Z",
              },
            ],
          });
        }
        if (url.includes("/api/audit/login-stats") || url.includes("/api/ops/login-activity")) {
          return json([
            { dateUtc: "2026-12-17", successCount: 3, failedCount: 1, lockedOutCount: 0 },
          ]);
        }
        if (url.endsWith("/api/admin/users/sessions")) {
          return json([
            {
              id: "sess-1",
              userId,
              username: "admin.sys1",
              clientApp: "AdminWeb",
              deviceName: "Workstation-IT",
              ipAddress: "10.0.0.5",
            },
          ]);
        }
        if (url.endsWith("/api/admin/governance/permission-overrides")) {
          return json([
            {
              id: "ov-1",
              userId,
              permissionId: permId,
              permissionCode: "Directory.Create",
              isGranted: true,
            },
          ]);
        }
        if (url.endsWith(`/api/admin/users/${userId}/year-access`)) {
          return json([{ hijriYear: 1447, canRead: true, canRegister: false }]);
        }
        if (url.endsWith("/health")) {
          return new Response("Healthy", { status: 200 });
        }
        if (url.includes("/api/audit/logs")) {
          return json({ items: [] });
        }
        return json([]);
      }),
    );

    const snap = await fetchFullAdminSnapshot();

    expect(
      requestedUrls.some((u) => u.includes("/api/directory/employees?inboxEligibleOnly=false")),
    ).toBe(true);
    expect(snap.data.roleTemplates[0]!.roleCode).toBe("AuditReviewer");
    expect(snap.data.permissionDefs[0]!.permissionCode).toBe("Directory.Create");
    expect(snap.data.permissionDefs[0]!.titleAr).toBe("إنشاء");
    expect(snap.data.sla[0]!.name).toBe("عاجل");
    expect(snap.data.sla[0]!.value).toBe("2");
    expect(snap.data.logins[0]!.user).toBe("admin.sys1");
    expect(snap.data.sessions).toHaveLength(1);
    expect(snap.data.sessions[0]!.device).toContain("AdminWeb");
    expect(snap.data.users[0]!.role).toBe("مراقب تدقيق");
    expect(snap.data.users[0]!.excludeFromInboxes).toBe(true);
    expect(snap.data.users[0]!.overrides["5-1"]).toBe(true);
    expect(snap.data.users[0]!.years).toEqual(["1447"]);
    expect(snap.data.loginStats[0]!.successCount).toBe(3);
  });
});
