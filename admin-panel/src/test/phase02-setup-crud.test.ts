import { describe, it, expect, vi, beforeEach } from "vitest";
import { fetchFullAdminSnapshot } from "../api/adminSync";
import { clearAuthSession, saveAuthSession } from "../api/client";

describe("Phase 02 zero-seed sync & full admin CRUD metadata", () => {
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
        username: "admin.root",
        fullNameAr: "مسؤول النظام",
        jobTitleAr: "مدير",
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

  it("maps hierarchical departments, standalone employee flags, SLA thresholds, and lookups", async () => {
    const deptParent = "11111111-1111-1111-1111-111111111111";
    const deptChild = "22222222-2222-2222-2222-222222222222";
    const empId = "33333333-3333-3333-3333-333333333333";

    const json = (payload: unknown) =>
      new Response(JSON.stringify(payload), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });

    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.endsWith("/api/admin/governance/departments")) {
          return json([
            {
              id: deptParent,
              code: "DEP-TOP",
              nameAr: "الرئاسة",
              parentDepartmentId: null,
              managerEmployeeId: empId,
              sections: [],
            },
            {
              id: deptChild,
              code: "DEP-SUB",
              nameAr: "إدارة فرعية",
              parentDepartmentId: deptParent,
              managerEmployeeId: null,
              sections: [],
            },
          ]);
        }
        if (url.endsWith("/api/admin/employees")) {
          return json([
            {
              id: empId,
              employeeNumber: "EMP-10",
              fullNameAr: "موظف مستقل",
              jobTitleAr: "باحث",
              departmentId: deptParent,
              sectionId: null,
              hasUserAccount: false,
              openReferralsCount: 0,
              isActive: true,
            },
          ]);
        }
        if (url.endsWith("/api/admin/config/sla-policies")) {
          return json([
            {
              id: "sla-1",
              priority: 2,
              targetResponseWorkdays: 3,
              warningThresholdPercent: 75,
              escalationToManagerWorkdays: 4,
              escalationToExecutiveWorkdays: 6,
              isActive: true,
            },
          ]);
        }
        if (url.endsWith("/api/admin/config/lookups")) {
          return json([
            {
              id: "lkp-1",
              category: "Classification",
              code: "CUSTOM",
              nameAr: "تصنيف مؤسسي مخصص",
              displayOrder: 1,
              isActive: true,
            },
          ]);
        }
        if (url.endsWith("/health")) {
          return new Response("Healthy", { status: 200 });
        }
        if (url.includes("/api/audit/logs") || url.includes("/api/audit/login-logs")) {
          return json({ items: [] });
        }
        return json([]);
      }),
    );

    const snap = await fetchFullAdminSnapshot();
    expect(snap.data.departments[1]!.parentDepartmentRawId).toBe(deptParent);
    expect(snap.data.departments[0]!.managerEmployeeRawId).toBe(empId);
    expect(snap.data.employees[0]!.hasUserAccount).toBe(false);
    expect(snap.data.sla[0]!.warningThresholdPercent).toBe(75);
    expect(snap.data.references[0]!.name).toBe("تصنيف مؤسسي مخصص");
    expect(snap.data.references[0]!.detail).toBe("Classification");
  });
});
