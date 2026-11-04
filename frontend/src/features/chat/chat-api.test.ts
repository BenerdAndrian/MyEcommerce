import { describe, expect, it } from "vitest";
import { chatFormData, flattenMessages, type ChatMessage } from "./chat-api";

const msg = (id: number): ChatMessage => ({
  id,
  conversationId: 1,
  senderUserId: 1,
  kind: 0,
  text: `m${id}`,
  contextKind: null,
  contextId: null,
  createdAt: "2026-11-04T00:00:00Z",
  expectedReplyAt: null,
  unavailable: false,
  attachments: [],
});

describe("flattenMessages", () => {
  it("các trang mới → cũ thành một danh sách cũ → mới, bỏ trùng", () => {
    const pages = [
      { items: [msg(5), msg(4)], nextBeforeId: 4 },
      { items: [msg(4), msg(3)], nextBeforeId: null },
    ];
    expect(flattenMessages(pages).map((m) => m.id)).toEqual([3, 4, 5]);
  });
});

describe("chatFormData", () => {
  it("ClientKey + nội dung đã cắt + ngữ cảnh đơn", () => {
    const form = chatFormData({ clientKey: "k1", text: " chào ", files: [], contextKind: 0, contextId: 9 });
    expect(form.get("ClientKey")).toBe("k1");
    expect(form.get("Text")).toBe("chào");
    expect(form.get("ContextKind")).toBe("0");
    expect(form.get("ContextId")).toBe("9");
  });

  it("chỉ có ảnh: không gửi Text", () => {
    const form = chatFormData({ clientKey: "k2", text: "  ", files: [new File(["x"], "a.png")] });
    expect(form.has("Text")).toBe(false);
    expect(form.getAll("Files")).toHaveLength(1);
  });
});
