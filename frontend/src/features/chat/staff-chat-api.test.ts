import { describe, expect, it } from "vitest";
import { ChatStatus, conversationActions, hasUnread, type StaffConversation } from "./staff-chat-api";

const conversation = (patch: Partial<StaffConversation>): StaffConversation => ({
  id: 1,
  customerUserId: 50,
  storeId: null,
  assignedUserId: null,
  status: ChatStatus.Pending,
  lastMessageAt: "2026-11-05T01:00:00Z",
  blocked: false,
  lastReadMessageId: 0,
  customerReadMessageId: 0,
  staffReadMessageId: 0,
  customerName: "khach",
  assignedUserName: null,
  lastMessageId: 10,
  lastMessageText: "Xin chào",
  lastMessageKind: 0,
  ...patch,
});

const staff = { id: 7, isAdmin: false };
const admin = { id: 1, isAdmin: true };

describe("hộp chat nhân viên", () => {
  it("hội thoại đang chờ: ai cũng nhận được, chưa trả lời được", () => {
    const can = conversationActions(conversation({}), staff);
    expect(can.canClaim).toBe(true);
    expect(can.canReply).toBe(false);
    expect(can.canClose).toBe(false);
  });

  it("người phụ trách trả lời / trả về hàng chờ / đóng; nhân viên khác chỉ xem", () => {
    const open = conversation({ status: ChatStatus.Open, assignedUserId: 7 });
    expect(conversationActions(open, staff)).toMatchObject({
      canClaim: false,
      canReply: true,
      canRelease: true,
      canClose: true,
    });
    expect(conversationActions(open, { id: 8, isAdmin: false })).toMatchObject({
      canReply: false,
      canRelease: false,
      canClose: false,
      canTakeOver: false,
    });
  });

  it("Admin nhận thay hội thoại người khác đang giữ, chặn được khách; hội thoại đã đóng không thao tác", () => {
    const open = conversation({ status: ChatStatus.Open, assignedUserId: 7 });
    expect(conversationActions(open, admin)).toMatchObject({ canTakeOver: true, canReply: false, canBlock: true });
    const closed = conversation({ status: ChatStatus.Closed, assignedUserId: 7 });
    expect(conversationActions(closed, admin)).toMatchObject({ canClaim: false, canReply: false, canClose: false });
  });

  it("chấm chưa đọc khi tin mới nhất sau dấu đọc của người xem", () => {
    expect(hasUnread(conversation({ lastMessageId: 10, lastReadMessageId: 9 }))).toBe(true);
    expect(hasUnread(conversation({ lastMessageId: 10, lastReadMessageId: 10 }))).toBe(false);
  });
});
