"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { PagedResult } from "@/features/catalog/types";
import { reportPayload, type ReportQuery } from "./report-rules";

// Endpoint IActionResult chưa có schema: kiểu khớp DTO backend, khai báo một chỗ.
export type Report = {
  reportId: number;
  targetType: number;
  targetId: number;
  status: number;
  createdAt: string;
  reporterCount: number;
  reporters: { userId: number; userName: string; reasonTitle: string | null; note: string | null; createdAt: string }[];
  resolvedAt: string | null;
  resolvedByUserId: number | null;
  resolvedByUserName: string | null;
  resolutionNote: string | null;
};
export type ReportReason = {
  reportReasonTemplateId: number;
  reportTargetId: number;
  reportTargetName: string;
  reportTitle: string;
  message: string;
  sortOrder: number;
  isActive: boolean;
};

export function useReports(query: ReportQuery, mine = false) {
  return useQuery({
    queryKey: ["reports", mine ? "mine" : "admin", query],
    queryFn: async () =>
      (
        await api.GET(mine ? "/api/reports/me" : "/api/reports", {
          params: {
            query: {
              Status: query.status as 0 | 1 | 2 | 3 | 4 | 5 | undefined,
              ReportTargetId: query.target,
              Search: query.search,
              Page: query.page,
              PageSize: 20,
              SortBy: "CreatedAt",
              Descending: true,
            },
          },
        })
      ).data as unknown as PagedResult<Report>,
  });
}
export function useReport(id: number) {
  return useQuery({
    queryKey: ["reports", "detail", id],
    queryFn: async () =>
      (await api.GET("/api/reports/{reportId}", { params: { path: { reportId: id } } })).data as unknown as Report,
  });
}
export function useReportReasons(targetId: number, enabled = true) {
  return useQuery({
    queryKey: ["report-reasons", "public", targetId],
    enabled,
    queryFn: async () =>
      (await api.GET("/api/report-reason-templates", { params: { query: { targetId } } }))
        .data as unknown as ReportReason[],
  });
}
export function useFileReport() {
  const cache = useQueryClient();
  return useMutation({
    mutationFn: async (input: ReturnType<typeof reportPayload>) =>
      (await api.POST("/api/reports", { body: input })).data as unknown as { reportId: number },
    onSuccess: () => cache.invalidateQueries({ queryKey: ["reports"] }),
  });
}
export function useReportAction() {
  const cache = useQueryClient();
  return useMutation({
    mutationFn: async (action: { id: number; kind: "accept" | "reject" | "withdraw"; note?: string }) => {
      const params = { path: { reportId: action.id } };
      if (action.kind === "withdraw") await api.DELETE("/api/reports/{reportId}/me", { params });
      else
        await api.POST(action.kind === "accept" ? "/api/reports/{reportId}/accept" : "/api/reports/{reportId}/reject", {
          params,
          body: { note: action.note?.trim() || undefined },
        });
    },
    onSettled: async () => {
      await Promise.all(
        ["reports", "moderation", "products", "comments", "chat"].map((key) =>
          cache.invalidateQueries({ queryKey: [key] }),
        ),
      );
    },
  });
}
