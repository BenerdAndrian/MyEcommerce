"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { VIETNAM_COUNTRY_ID, type AddressPreview } from "@/features/account/address-api";
import { api } from "@/lib/api/client";

// Kho (Admin): danh sách, tạo / sửa (địa chỉ phải có toạ độ: xem trước → token), phân công nhân viên kho

export type AdminWarehouse = {
  warehouseID: number;
  warehouseName: string;
  addressDetail: string;
  contactPhone: string | null;
  provinceId: number | null;
  provinceName: string | null;
  wardId: number | null;
  wardName: string | null;
  countryId: number;
  countryName: string | null;
  latitude: number | null;
  longitude: number | null;
  isActive: boolean;
  acceptsOnlineOrders: boolean;
};

export type WarehouseInput = {
  warehouseName: string;
  addressDetail: string;
  contactPhone: string | null;
  provinceId: number;
  wardId: number;
  isActive: boolean;
  acceptsOnlineOrders: boolean;
  // Có khi tạo mới hoặc đổi địa chỉ (backend bắt buộc khi địa chỉ đổi)
  previewToken: string | null;
  latitude: number | null;
  longitude: number | null;
};

export type WarehouseStaff = { userId: number; userName: string; warehouseId: number; createdAt: string };

const WAREHOUSES_KEY = ["admin-warehouses"] as const;
const STAFF_KEY = ["admin-warehouse-staff"] as const;

// enabled = false: người không phải Admin (API trả 403) không gọi
export function useAdminWarehouses(enabled = true) {
  return useQuery({
    queryKey: WAREHOUSES_KEY,
    enabled,
    queryFn: async () => (await api.GET("/api/Warehouse")).data as unknown as AdminWarehouse[],
  });
}

// Kho người đang đăng nhập được xem (GET api/warehouse/my-warehouses): Admin mọi kho, nhân viên kho chỉ kho được
// phân công. Dùng cho bộ lọc / tên kho ở các màn kho mà cả hai vai trò cùng mở (api/Warehouse chỉ Admin đọc được).
export type MyWarehouse = { warehouseId: number; warehouseName: string; isActive: boolean };

export function useMyWarehouses(enabled = true) {
  return useQuery({
    queryKey: ["my-warehouses"],
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => ((await api.GET("/api/warehouse/my-warehouses")).data ?? []) as unknown as MyWarehouse[],
  });
}

// Tên kho theo id (không có trong danh sách → "Kho #id")
export function warehouseLabel(warehouses: readonly MyWarehouse[] | undefined, id: number): string {
  return warehouses?.find((w) => w.warehouseId === id)?.warehouseName ?? `Kho #${id}`;
}

export async function previewWarehouseAddress(input: { provinceId: number; wardId: number; addressDetail: string }) {
  return (await api.POST("/api/Warehouse/preview", { body: { countryId: VIETNAM_COUNTRY_ID, ...input } }))
    .data as unknown as AddressPreview;
}

export function useWarehouseMutations() {
  const queryClient = useQueryClient();
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: WAREHOUSES_KEY }),
      // Danh sách kho rút gọn dùng ở form sản phẩm (tồn đầu kỳ) + bộ lọc kho của các màn kho
      queryClient.invalidateQueries({ queryKey: ["warehouses"] }),
      queryClient.invalidateQueries({ queryKey: ["my-warehouses"] }),
    ]);
  return {
    save: useMutation({
      mutationFn: async ({ id, input }: { id: number | null; input: WarehouseInput }) => {
        const body = { ...input, countryId: VIETNAM_COUNTRY_ID };
        if (id === null) await api.POST("/api/Warehouse", { body: { ...body, previewToken: input.previewToken! } });
        else await api.PUT("/api/Warehouse/{id}", { params: { path: { id } }, body });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/Warehouse/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}

export function useWarehouseStaff() {
  return useQuery({
    queryKey: STAFF_KEY,
    queryFn: async () => (await api.GET("/api/admin/warehouse-staff")).data as unknown as WarehouseStaff[],
  });
}

// Người được phân công phải có vai trò Warehouse (gán ở màn Người dùng); quyền kho đọc DB nên có hiệu lực ngay
export function useStaffAssignment() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ userId, warehouseId, assign }: { userId: number; warehouseId: number; assign: boolean }) => {
      const params = { params: { path: { userId, warehouseId } } };
      if (assign) await api.PUT("/api/admin/warehouse-staff/users/{userId}/warehouses/{warehouseId}", params);
      else await api.DELETE("/api/admin/warehouse-staff/users/{userId}/warehouses/{warehouseId}", params);
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STAFF_KEY }),
  });
}
