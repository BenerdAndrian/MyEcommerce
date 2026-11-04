"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { BusinessSetting, BusinessSettingChange } from "./settings-rules";

// Cài đặt kinh doanh (Admin): đọc tất cả, đổi một khóa (bắt buộc lý do, backend ghi lịch sử ai / khi nào / cũ → mới).
const KEY = ["business-settings"] as const;

export function useBusinessSettings() {
  return useQuery({
    queryKey: KEY,
    queryFn: async () => (await api.GET("/api/admin/business-settings")).data as unknown as BusinessSetting[],
  });
}

export function useSettingHistory(key: string, enabled: boolean) {
  return useQuery({
    queryKey: [...KEY, "history", key],
    enabled,
    queryFn: async () =>
      (await api.GET("/api/admin/business-settings/{key}/history", { params: { path: { key } } }))
        .data as unknown as BusinessSettingChange[],
  });
}

export function useUpdateSetting() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ key, value, reason }: { key: string; value: number; reason: string }) =>
      (
        await api.PUT("/api/admin/business-settings/{key}", {
          params: { path: { key } },
          body: { value, reason: reason.trim() },
        })
      ).data as unknown as BusinessSetting,
    onSuccess: (_, { key }) =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: KEY, exact: true }),
        queryClient.invalidateQueries({ queryKey: [...KEY, "history", key] }),
      ]),
  });
}
