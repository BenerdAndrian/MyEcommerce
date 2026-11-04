import { describe, expect, it } from "vitest";
import { plainTextAsJson } from "./client";

describe("plainTextAsJson", () => {
  it("bọc phản hồi text/plain thành chuỗi JSON (endpoint cũ trả chuỗi thuần)", async () => {
    const wrapped = await plainTextAsJson(
      new Response("set default thành công.", {
        status: 200,
        headers: { "content-type": "text/plain; charset=utf-8" },
      }),
    );
    expect(wrapped?.headers.get("content-type")).toBe("application/json");
    expect(await wrapped?.json()).toBe("set default thành công.");
  });

  it("phản hồi JSON giữ nguyên", async () => {
    const json = new Response("{}", { status: 200, headers: { "content-type": "application/json" } });
    expect(await plainTextAsJson(json)).toBeUndefined();
  });
});
