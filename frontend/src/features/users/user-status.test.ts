import { describe, expect, it } from "vitest";
import { accountStatus, addableRoles, removableRoles } from "./user-status";

const base = { deletedAt: null, lockedAt: null, deletionRequestedAt: null };

describe("accountStatus", () => {
  it("is active when no marker is set", () => {
    expect(accountStatus(base)).toBe("active");
  });

  it("prefers deleted over locked and pending deletion", () => {
    expect(
      accountStatus({ deletedAt: "2026-11-01T00:00:00Z", lockedAt: "2026-10-01T00:00:00Z", deletionRequestedAt: "x" }),
    ).toBe("deleted");
  });

  it("prefers locked over pending deletion", () => {
    expect(accountStatus({ ...base, lockedAt: "2026-10-01T00:00:00Z", deletionRequestedAt: "x" })).toBe("locked");
  });

  it("shows a pending deletion request", () => {
    expect(accountStatus({ ...base, deletionRequestedAt: "2026-10-01T00:00:00Z" })).toBe("pendingDeletion");
  });
});

describe("roles", () => {
  it("never offers to remove the primary role", () => {
    expect(removableRoles(["Admin", "Warehouse"], "admin")).toEqual(["Warehouse"]);
  });

  it("offers only roles the account does not hold", () => {
    expect(addableRoles(["Admin", "Customer", "Warehouse"], ["customer"])).toEqual(["Admin", "Warehouse"]);
  });
});
