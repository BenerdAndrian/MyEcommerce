import { describe, expect, it } from "vitest";
import { readToken } from "./token";

function jwt(claims: Record<string, unknown>) {
  const encode = (value: unknown) =>
    Buffer.from(JSON.stringify(value)).toString("base64").replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  return `${encode({ alg: "HS256" })}.${encode(claims)}.signature`;
}

const NOW = Date.UTC(2026, 10, 3);
const claims = {
  "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier": "7",
  "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name": "minh",
  "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress": "minh@example.com",
  "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": ["Customer", "Admin"],
  exp: NOW / 1000 + 3600,
};

describe("readToken", () => {
  it("đọc claim ASP.NET (tên dài) của token còn hạn", () => {
    expect(readToken(jwt(claims), NOW)).toEqual({
      id: 7,
      userName: "minh",
      email: "minh@example.com",
      roles: ["Customer", "Admin"],
      expiresAt: NOW + 3_600_000,
    });
  });

  it("một vai trò (chuỗi) cũng thành mảng", () => {
    expect(
      readToken(jwt({ ...claims, "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": "Customer" }), NOW)
        ?.roles,
    ).toEqual(["Customer"]);
  });

  it("token hết hạn hoặc hỏng → null", () => {
    expect(readToken(jwt({ ...claims, exp: NOW / 1000 - 1 }), NOW)).toBeNull();
    expect(readToken("not-a-jwt", NOW)).toBeNull();
    expect(readToken("a.%%%.c", NOW)).toBeNull();
  });
});
