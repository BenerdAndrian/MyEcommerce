import { describe, expect, it } from "vitest";
import { clientIpFrom } from "./client-ip";

describe("clientIpFrom", () => {
  it("trusts nothing when Next is reached directly", () => {
    expect(clientIpFrom("203.0.113.9", 0)).toBeNull();
  });

  it("takes the address appended by the outermost trusted proxy, ignoring what the browser sent", () => {
    // trình duyệt giả "1.2.3.4", nginx nối IP thật 203.0.113.9
    expect(clientIpFrom("1.2.3.4, 203.0.113.9", 1)).toBe("203.0.113.9");
    // load balancer → nginx: IP người dùng là mục thứ 2 tính từ cuối
    expect(clientIpFrom("1.2.3.4, 203.0.113.9, 10.0.0.5", 2)).toBe("203.0.113.9");
    expect(clientIpFrom("2001:db8::1", 1)).toBe("2001:db8::1");
  });

  it("returns nothing for a missing, short or malformed header", () => {
    expect(clientIpFrom(null, 1)).toBeNull();
    expect(clientIpFrom("203.0.113.9", 2)).toBeNull();
    expect(clientIpFrom("not-an-ip", 1)).toBeNull();
  });
});
