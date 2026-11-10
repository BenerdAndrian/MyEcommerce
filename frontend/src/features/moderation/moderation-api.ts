"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, type Schemas } from "@/lib/api/client";
import { commentFormData } from "@/features/reviews/reviews-api";
import { postForm } from "@/lib/api/form";
import type { ReportReason } from "@/features/reports/reports-api";

// Kiểu lấy thẳng từ OpenAPI (danh sách kiểm duyệt có replyCount; chi tiết có ảnh, không có replyCount)
export type ModerationComment = Schemas["CommentResponseDto"];
export type CommentDetail = Schemas["CommentDetailsResponseDto"];
export type ReasonInput = Pick<ReportReason, "reportTargetId" | "reportTitle" | "message" | "sortOrder" | "isActive">;
export function useModerationComments() {
  return useQuery({
    queryKey: ["moderation", "comments"],
    queryFn: async () => (await api.GET("/api/comments")).data! satisfies ModerationComment[],
  });
}
export function useModerationComment(id: number) {
  return useQuery({
    queryKey: ["moderation", "comment", id],
    queryFn: async () =>
      (await api.GET("/api/comments/{id}", { params: { path: { id } } })).data! satisfies CommentDetail,
  });
}
export function useModerateComment() {
  const cache = useQueryClient();
  return useMutation({
    mutationFn: async (action: { id: number; kind: "hide" | "show" | "delete" | "reply"; content?: string }) => {
      const params = { path: { id: action.id } };
      if (action.kind === "delete") await api.DELETE("/api/comments/{id}", { params });
      else if (action.kind === "reply")
        await postForm(`/api/comments/${action.id}/replies`, commentFormData(action.content ?? "", []));
      else
        await api.PATCH(action.kind === "hide" ? "/api/comments/{id}/deactivate" : "/api/comments/{id}/activate", {
          params,
        });
    },
    onSettled: async () => {
      await Promise.all(
        ["moderation", "products", "comments"].map((key) => cache.invalidateQueries({ queryKey: [key] })),
      );
    },
  });
}
export function useAdminReportReasons() {
  return useQuery({
    queryKey: ["report-reasons", "admin"],
    queryFn: async () => (await api.GET("/api/admin/report-reason-templates")).data! satisfies ReportReason[],
  });
}
export function useReportReasonAction() {
  const cache = useQueryClient();
  return useMutation({
    mutationFn: async (
      action:
        { kind: "save"; id?: number; body: ReasonInput } | { kind: "delete" | "activate" | "deactivate"; id: number },
    ) => {
      if (action.kind === "save") {
        if (action.id)
          await api.PUT("/api/admin/report-reason-templates/{id}", {
            params: { path: { id: action.id } },
            body: action.body,
          });
        else await api.POST("/api/admin/report-reason-templates", { body: action.body });
      } else {
        const params = { path: { id: action.id } };
        if (action.kind === "delete") await api.DELETE("/api/admin/report-reason-templates/{id}", { params });
        else
          await api.PATCH(
            action.kind === "activate"
              ? "/api/admin/report-reason-templates/{id}/activate"
              : "/api/admin/report-reason-templates/{id}/deactivate",
            { params },
          );
      }
    },
    onSettled: () => cache.invalidateQueries({ queryKey: ["report-reasons"] }),
  });
}
