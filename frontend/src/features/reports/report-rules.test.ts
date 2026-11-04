import { describe, expect, it } from "vitest";
import {
  acceptanceEffect,
  canResolveReport,
  canWithdrawReport,
  parseReportQuery,
  reportPayload,
  reportsHref,
} from "./report-rules";
import { filterComments } from "@/features/moderation/comment-moderation";
import type { ModerationComment } from "@/features/moderation/moderation-api";
import { reasonPayload } from "@/features/moderation/report-reasons";

describe("report contracts", () => {
  it("allows resolution of legacy confirmed / processing but withdrawal only while pending", () => {
    expect([0, 1, 2, 3, 4, 5, 99].map(canResolveReport)).toEqual([true, true, true, false, false, false, false]);
    expect([0, 1, 2, 4, 5].map(canWithdrawReport)).toEqual([true, false, false, false, false]);
  });
  it("preserves Pending=0, all, target and page in URLs", () => {
    const query = parseReportQuery(new URLSearchParams("status=0&target=3&page=4&q=spam"));
    expect(query).toEqual({ status: 0, target: 3, page: 4, search: "spam" });
    expect(parseReportQuery(new URLSearchParams(reportsHref(query, { status: undefined }).split("?")[1]))).toEqual({
      status: undefined,
      target: 3,
      page: 1,
      search: "spam",
    });
  });
  it("rejects unknown filters and bounds search", () => {
    expect(parseReportQuery(new URLSearchParams(`status=-1&target=8&page=1.5&q=${"a".repeat(105)}`))).toEqual({
      status: 0,
      target: undefined,
      page: 1,
      search: "a".repeat(100),
    });
  });
  it("does not imply accepting a product report disables the product", () => {
    expect(acceptanceEffect(2)).toContain("vẫn giữ trạng thái");
    expect(acceptanceEffect(1)).toContain("bị ẩn");
    expect(acceptanceEffect(3)).toContain("tệp đính kèm");
  });
  it("accepts either a reason or text but never a blank report", () => {
    expect(() => reportPayload(1, 1, "", "  ")).toThrow();
    expect(reportPayload(1, 1, "5", "").reportReasonTemplateId).toBe(5);
    expect(() => reportPayload(1, 1, "5", "a".repeat(1001))).toThrow();
  });
  it("filters hidden comments using backend status, including replies", () => {
    const rows = [
      { commentId: 1, isActive: true, createdAt: "2026-11-01", content: "Hiện", userName: "A", productName: "Giày" },
      {
        commentId: 2,
        isActive: false,
        createdAt: "2026-11-02",
        content: "Ẩn",
        userName: "B",
        productName: "Giày",
        parentCommentId: 1,
      },
    ] as ModerationComment[];
    expect(filterComments(rows, "giày", "hidden").map((r) => r.commentId)).toEqual([2]);
    expect(filterComments(rows, "", "all", 1).map((r) => r.commentId)).toEqual([1]);
    expect(filterComments(rows, "", "all").map((r) => r.commentId)).toEqual([2, 1]);
  });
  it("validates reason order and preserves disabled state", () => {
    const form = {
      reportTargetId: "3",
      reportTitle: " Spam ",
      message: " Quảng cáo ",
      sortOrder: "0",
      isActive: "false",
    };
    expect(reasonPayload(form)).toEqual({
      reportTargetId: 3,
      reportTitle: "Spam",
      message: "Quảng cáo",
      sortOrder: 0,
      isActive: false,
    });
    for (const sortOrder of ["", "-1", "1.5", "10001", "abc"])
      expect(() => reasonPayload({ ...form, sortOrder })).toThrow();
  });
});
