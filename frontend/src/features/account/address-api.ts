"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { UserAddress } from "./types";

// Sổ địa chỉ + danh mục hành chính. Địa chỉ Việt Nam = tỉnh/thành (cấp 1) + phường/xã (cấp 2) theo dữ liệu backend.

export const VIETNAM_COUNTRY_ID = 243;
export const ADDRESSES_QUERY_KEY = ["addresses"] as const;

export type LocationOption = { id: number; name: string };

// Kết quả POST /api/UserAddress/preview: toạ độ gợi ý + token phải gửi kèm khi lưu địa chỉ
export type AddressPreview = {
  previewToken: string;
  latitude: number | null;
  longitude: number | null;
  isReliable: boolean;
  needsConfirmation: boolean;
};

export function useAddresses(enabled = true) {
  return useQuery({
    queryKey: ADDRESSES_QUERY_KEY,
    enabled,
    queryFn: async () => ((await api.GET("/api/UserAddress")).data ?? []) as unknown as UserAddress[],
  });
}

export function useProvinces(countryId = VIETNAM_COUNTRY_ID) {
  return useQuery({
    queryKey: ["locations", countryId],
    staleTime: Infinity,
    queryFn: async () => {
      const data = (await api.GET("/api/Location/{countryId}/1stUnit", { params: { path: { countryId } } }))
        .data as unknown as { firstUnitLocationId: number; firstUnitLocationName: string }[];
      return data
        .map((item) => ({ id: item.firstUnitLocationId, name: item.firstUnitLocationName }))
        .sort((a, b) => a.name.localeCompare(b.name, "vi"));
    },
  });
}

export function useWards(provinceId: number | null, countryId = VIETNAM_COUNTRY_ID) {
  return useQuery({
    queryKey: ["locations", countryId, provinceId],
    enabled: provinceId !== null,
    staleTime: Infinity,
    queryFn: async () => {
      const data = (
        await api.GET("/api/Location/{countryId}/{firstUnitId}/2ndUnit", {
          params: { path: { countryId, firstUnitId: provinceId! } },
        })
      ).data as unknown as { secondUnitLocationId: number; secondUnitLocationName: string }[];
      return data
        .map((item) => ({ id: item.secondUnitLocationId, name: item.secondUnitLocationName }))
        .sort((a, b) => a.name.localeCompare(b.name, "vi"));
    },
  });
}

export async function previewAddress(input: {
  provinceId: number;
  wardId: number;
  addressDetail: string;
}): Promise<AddressPreview> {
  const response = await api.POST("/api/UserAddress/preview", {
    body: { countryId: VIETNAM_COUNTRY_ID, ...input },
  });
  return response.data as unknown as AddressPreview;
}

export type NewAddress = {
  receiverName: string;
  receiverPhone: string;
  provinceId: number;
  wardId: number;
  addressDetail: string;
  isDefault: boolean;
  previewToken: string;
  latitude: number;
  longitude: number;
};

export function useCreateAddress() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: NewAddress) =>
      (await api.POST("/api/UserAddress", { body: { countryId: VIETNAM_COUNTRY_ID, ...input } }))
        .data as unknown as UserAddress,
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ADDRESSES_QUERY_KEY }),
  });
}

// Sửa địa chỉ: chỉ đổi người nhận / SĐT / mặc định thì không cần vị trí; đổi địa chỉ thì phải gửi previewToken + toạ độ đã xác nhận.
// Backend trả bool → đọc lại sổ địa chỉ để có bản mới nhất.
export type AddressUpdate = Omit<NewAddress, "previewToken" | "latitude" | "longitude"> & {
  previewToken: string | null;
  latitude: number | null;
  longitude: number | null;
};

export function useUpdateAddress() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ addressId, input }: { addressId: number; input: AddressUpdate }) => {
      await api.PUT("/api/UserAddress/{addressId}", {
        params: { path: { addressId } },
        body: { countryId: VIETNAM_COUNTRY_ID, ...input },
      });
      const list = await queryClient.fetchQuery({
        queryKey: ADDRESSES_QUERY_KEY,
        staleTime: 0,
        queryFn: async () => ((await api.GET("/api/UserAddress")).data ?? []) as unknown as UserAddress[],
      });
      const saved = list.find((x) => x.addressID === addressId);
      if (!saved) throw new Error("Không tìm thấy địa chỉ vừa sửa.");
      return saved;
    },
  });
}

export function useSetDefaultAddress() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (addressId: number) => {
      await api.PATCH("/api/UserAddress/{addressId}/default", { params: { path: { addressId } } });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ADDRESSES_QUERY_KEY }),
  });
}

export function useDeleteAddress() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (addressId: number) => {
      await api.DELETE("/api/UserAddress/{addressId}", { params: { path: { addressId } } });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ADDRESSES_QUERY_KEY }),
  });
}

// Một dòng địa chỉ để hiển thị: số nhà/đường, phường/xã, tỉnh/thành (hoặc thành phố, bang với địa chỉ quốc tế)
export function formatAddress(address: UserAddress): string {
  return [
    address.addressDetail,
    address.secondUnitName ?? address.city,
    address.firstUnitName ?? address.stateProvince,
    address.countryId === VIETNAM_COUNTRY_ID ? null : address.countryName,
  ]
    .filter(Boolean)
    .join(", ");
}
