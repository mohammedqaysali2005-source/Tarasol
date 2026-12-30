import fs from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

describe("Phase 06 Scoped Notifications & Delegation Controls", () => {
  it("Config.tsx exposes Workflow:EnableScopedManagerNotifications toggle and Approvals.tsx supports includesRoutingReply", () => {
    const configSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Config.tsx"),
      "utf8",
    );
    expect(configSrc).toContain("Workflow:EnableScopedManagerNotifications");
    expect(configSrc).toContain("BR-COMM-SCOPE");

    const approvalsSrc = fs.readFileSync(
      path.resolve(process.cwd(), "src/components/admin/Approvals.tsx"),
      "utf8",
    );
    expect(approvalsSrc).toContain("includesRoutingReply");
    expect(approvalsSrc).toContain("/api/admin/governance/delegations");

    const syncSrc = fs.readFileSync(path.resolve(process.cwd(), "src/api/adminSync.ts"), "utf8");
    expect(syncSrc).toContain("enableScopedManagerNotifications");
  });
});
