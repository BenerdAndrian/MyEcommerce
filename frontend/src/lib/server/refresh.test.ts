// @vitest-environment node
import http from "node:http";
import type { AddressInfo } from "node:net";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { exchangeRefreshToken, needsRenewal } from "./refresh";

// JWT không ký (chỉ phần claim được đọc ở frontend), hết hạn sau `seconds`
function jwt(seconds: number) {
  const part = (value: object) => Buffer.from(JSON.stringify(value)).toString("base64url");
  return `${part({ alg: "none" })}.${part({ sub: "1", exp: Math.floor(Date.now() / 1000) + seconds })}.sig`;
}

// Backend giả: "good" đổi được (đếm số lần gọi), còn lại 401
let calls = 0;
let backend: http.Server;
beforeAll(async () => {
  backend = http.createServer((req, res) => {
    let body = "";
    req.on("data", (chunk) => (body += chunk));
    req.on("end", () => {
      const { refreshToken } = JSON.parse(body) as { refreshToken: string };
      if (refreshToken !== "good") {
        res.writeHead(401).end();
        return;
      }
      calls++;
      res.writeHead(200, { "content-type": "application/json" });
      res.end(
        JSON.stringify({
          accessToken: jwt(3600),
          expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
          refreshToken: "next",
          refreshExpiresAt: new Date(Date.now() + 14 * 86_400_000).toISOString(),
        }),
      );
    });
  });
  await new Promise<void>((resolve) => backend.listen(0, "127.0.0.1", resolve));
  process.env.BACKEND_URL = `http://127.0.0.1:${(backend.address() as AddressInfo).port}`;
  process.env.APP_ORIGIN = "http://localhost:3000";
});
afterAll(() => new Promise<void>((resolve) => backend.close(() => resolve())));

describe("session renewal", () => {
  it("renews a missing, expired or nearly expired access token", () => {
    expect(needsRenewal(undefined)).toBe(true);
    expect(needsRenewal(jwt(-10))).toBe(true);
    expect(needsRenewal(jwt(30))).toBe(true);
    expect(needsRenewal(jwt(600))).toBe(false);
  });

  it("exchanges a refresh token once for parallel requests and reports a rejected token as null", async () => {
    const [first, second] = await Promise.all([exchangeRefreshToken("good"), exchangeRefreshToken("good")]);
    expect(calls).toBe(1);
    expect(first?.refreshToken).toBe("next");
    expect(second).toBe(first);
    expect(await exchangeRefreshToken("revoked")).toBeNull();
  });
});
