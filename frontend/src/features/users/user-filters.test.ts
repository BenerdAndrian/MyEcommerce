import { describe, expect, it } from "vitest";
import { parseUserQuery, usersHref } from "./user-filters";

describe("parseUserQuery", () => {
  it("defaults to active accounts on page 1", () => {
    expect(parseUserQuery(new URLSearchParams())).toEqual({
      search: undefined,
      status: "active",
      role: undefined,
      page: 1,
    });
  });

  it("drops unknown statuses and bad pages", () => {
    const query = parseUserQuery(new URLSearchParams("status=hacked&page=-2&q=%20an%20&role=Warehouse"));
    expect(query).toEqual({ search: "an", status: "active", role: "Warehouse", page: 1 });
  });
});

describe("usersHref", () => {
  const query = { search: "an", status: "locked" as const, role: undefined, page: 3 };

  it("resets to page 1 when a filter changes", () => {
    expect(usersHref(query, { status: "all" })).toBe("/admin/users?q=an&status=all");
  });

  it("keeps filters when only the page changes", () => {
    expect(usersHref(query, { page: 4 })).toBe("/admin/users?q=an&status=locked&page=4");
  });

  it("writes nothing for defaults", () => {
    expect(usersHref({ status: "active", page: 1 }, {})).toBe("/admin/users");
  });
});
