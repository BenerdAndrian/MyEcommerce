// @vitest-environment node
import http from "node:http";
import type { AddressInfo } from "node:net";
import { NextRequest } from "next/server";
import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";

const session = vi.hoisted(() => ({ getFreshAccessToken: vi.fn(), clearSession: vi.fn() }));
vi.mock("@/lib/server/session", () => session);

// Backend giả: PUT /api/expired trả 401 mà không đọc body (như backend khi token hết hạn); còn lại trả lại body đã nhận
let backend: http.Server;
let origin: string;
beforeAll(async () => {
  backend = http.createServer((req, res) => {
    if (req.url === "/api/expired") {
      res.writeHead(401, { "content-type": "application/json" });
      res.end('{"message":"expired"}');
      return;
    }
    let received = "";
    req.on("data", (chunk) => (received += chunk));
    req.on("end", () => {
      res.writeHead(200, { "content-type": "application/json" });
      res.end(
        JSON.stringify({
          method: req.method,
          auth: req.headers.authorization ?? null,
          forwardedFor: req.headers["x-forwarded-for"] ?? null,
          received,
        }),
      );
    });
  });
  await new Promise<void>((resolve) => backend.listen(0, "127.0.0.1", resolve));
  origin = `http://127.0.0.1:${(backend.address() as AddressInfo).port}`;
  process.env.BACKEND_URL = origin;
  process.env.APP_ORIGIN = "http://localhost:3000";
});
afterAll(() => new Promise<void>((resolve) => backend.close(() => resolve())));
beforeEach(() => {
  session.getFreshAccessToken.mockReset().mockResolvedValue("token-1");
  session.clearSession.mockReset();
});

async function call(method: string, path: string[], body?: string) {
  const { PUT, POST } = await import("./route");
  const handler = method === "PUT" ? PUT : POST;
  const request = new NextRequest(`http://localhost:3000/bff/${path.join("/")}`, {
    method,
    body,
    headers: {
      origin: "http://localhost:3000",
      "content-type": "application/json",
      // trình duyệt tự gửi IP giả: không được tới backend khi không có proxy tin cậy
      "x-forwarded-for": "6.6.6.6",
    },
  });
  return handler(request, { params: Promise.resolve({ path }) });
}

describe("BFF proxy", () => {
  it("forwards a write with its body and the session token", async () => {
    const response = await call("POST", ["api", "echo"], '{"a":1}');
    expect(response.status).toBe(200);
    expect(await response.json()).toEqual({
      method: "POST",
      auth: "Bearer token-1",
      forwardedFor: null,
      received: '{"a":1}',
    });
  });

  it("passes a 401 on a write through and clears the expired session instead of reporting a connection error", async () => {
    const response = await call("PUT", ["api", "expired"], '{"bankName":"x"}');
    expect(response.status).toBe(401);
    expect(session.clearSession).toHaveBeenCalledOnce();
  });
});
