import { describe, it, expect, vi, beforeEach } from "vitest";
import {
  canChangeAdmin,
  canArchiveEmployee,
  clampOffset,
  loginValid,
  lockAfter,
  canApprove,
  isWorkday,
  evaluatePasswordStrength,
  createEmptyAdminData,
} from "../lib/governance";
import {
  loginAdminWeb,
  clearAuthSession,
  apiFetch,
  saveAuthSession,
  getAuthSession,
  ApiError,
} from "../api/client";

describe("Institutional governance safeguards", () => {
  beforeEach(() => {
    clearAuthSession();
    vi.restoreAllMocks();
  });

  it("BR-09 prevents freezing or demoting the last active IT administrator", () => {
    const d = createEmptyAdminData();
    d.users = [
      {
        id: 1,
        username: "admin1",
        employeeId: 1,
        role: "مسؤول نظام IT",
        status: "نشط",
        lastLogin: "",
        reset: false,
        rls: "الكل",
        clearance: "خاص",
        years: ["1448"],
        folders: [],
        overrides: {},
      },
      {
        id: 2,
        username: "admin2",
        employeeId: 2,
        role: "مسؤول نظام IT",
        status: "مجمّد",
        lastLogin: "",
        reset: false,
        rls: "الكل",
        clearance: "خاص",
        years: ["1448"],
        folders: [],
        overrides: {},
      },
    ];
    expect(canChangeAdmin(d.users, 1, "مجمّد", "مسؤول نظام IT")).toBe(false);
    expect(canChangeAdmin(d.users, 1, "نشط", "موظف قيد")).toBe(false);
    d.users[1]!.status = "نشط";
    expect(canChangeAdmin(d.users, 1, "مجمّد", "مسؤول نظام IT")).toBe(true);
  });

  it("BR-07 blocks archival of an employee with active user account or open referrals", () => {
    const d = createEmptyAdminData();
    d.employees = [
      { id: 1, name: "أحمد", sectionId: 1, referrals: 0, archived: false },
      { id: 2, name: "محمد", sectionId: 1, referrals: 2, archived: false },
      { id: 3, name: "سعيد", sectionId: 1, referrals: 0, archived: false },
    ];
    d.users = [
      {
        id: 1,
        username: "ahmed",
        employeeId: 1,
        role: "موظف قيد",
        status: "نشط",
        lastLogin: "",
        reset: false,
        rls: "القسم",
        clearance: "عام",
        years: ["1448"],
        folders: [],
        overrides: {},
      },
    ];

    expect(canArchiveEmployee(d, 1)).toBe(false);
    expect(canArchiveEmployee(d, 2)).toBe(false);
    expect(canArchiveEmployee(d, 3)).toBe(true);
  });

  it("limits Hijri offset to -2..+2 and enforces Sat-Wed workdays", () => {
    expect([clampOffset(-5), clampOffset(1), clampOffset(4)]).toEqual([-2, 1, 2]);
    expect([0, 1, 2, 3, 4, 5, 6].map(isWorkday)).toEqual([
      true,
      true,
      true,
      true,
      false,
      false,
      true,
    ]);
  });

  it("enforces login rules, 5-attempt lockout, Maker-Checker separation & password complexity", () => {
    expect(loginValid("admin", "abcdef")).toBe(true);
    expect(loginValid("", "abcdef")).toBe(false);
    expect(lockAfter(4)).toBe(false);
    expect(lockAfter(5)).toBe(true);
    expect(canApprove("سارة عبد الرحمن", "تمت المراجعة", "طارق الحرازي")).toBe(true);
    expect(canApprove("طارق الحرازي", "تمت المراجعة", "طارق الحرازي")).toBe(false);
    expect(evaluatePasswordStrength("12345")).toBe(false);
    expect(evaluatePasswordStrength("      ")).toBe(false);
    expect(evaluatePasswordStrength("123456")).toBe(true);
    expect(evaluatePasswordStrength("abcdef")).toBe(true);
    expect(evaluatePasswordStrength("Tarasol@Demo2026!")).toBe(true);
  });

  it("rejects non-ItSystemAdmin accounts from signing into AdminWeb portal", async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            accessToken: "emp-jwt",
            refreshToken: "emp-ref",
            user: {
              userId: "u1",
              username: "clerk1",
              fullNameAr: "موظف قيد",
              isAdminApp: false,
            },
          }),
          { status: 200, headers: { "Content-Type": "application/json" } },
        ),
      )
      .mockResolvedValueOnce(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);

    await expect(loginAdminWeb("clerk1", "Pass@12345")).rejects.toThrow(ApiError);
    expect(getAuthSession()).toBeNull();
  });

  it("automatically refreshes expired JWT on 401 and retries original request", async () => {
    saveAuthSession({
      accessToken: "expired-jwt",
      refreshToken: "valid-ref",
      accessTokenExpiresAtUtc: "2026-01-01T00:00:00Z",
      refreshTokenExpiresAtUtc: "2026-01-02T00:00:00Z",
      user: {
        userId: "u-admin",
        employeeId: "e-admin",
        username: "admin1",
        fullNameAr: "مدير تقنية المعلومات",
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
        serverUtcNow: "2026-12-16T00:00:00Z",
        serverHijriDate: "1448-06-27",
      },
    });

    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            accessToken: "fresh-jwt",
            refreshToken: "fresh-ref",
            user: { userId: "u-admin", isAdminApp: true },
          }),
          { status: 200, headers: { "Content-Type": "application/json" } },
        ),
      )
      .mockResolvedValueOnce(
        new Response(JSON.stringify([{ id: "u1" }]), {
          status: 200,
          headers: { "Content-Type": "application/json" },
        }),
      );
    vi.stubGlobal("fetch", fetchMock);

    const res = await apiFetch<Array<{ id: string }>>("/api/admin/users");
    expect(res).toEqual([{ id: "u1" }]);
    expect(getAuthSession()?.accessToken).toBe("fresh-jwt");
  });
});
