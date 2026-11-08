"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { api } from "@/lib/api/client";
import { postForm } from "@/lib/api/form";
import type { PromotionDetail, toPromotionPayload } from "./promotion-rules";

// Khuyến mãi, voucher, coupon, chiến dịch, hạng thành viên (Admin). Endpoint trả IActionResult → kiểu theo DTO backend.

export type PromotionSummary = {
  promotionId: number;
  promotionCode: string;
  promotionName: string;
  description: string | null;
  usedCount: number;
  createdAt: string;
  isActive: boolean;
  startedAt: string;
  endedAt: string | null;
  priority: number;
  isStackable: boolean;
  isUserAppliedPromotion: boolean;
  // Cần mã nhưng chưa có voucher / coupon nào dùng được → không ai được hưởng
  needsActiveCode: boolean;
  channels: number;
  usageLimit: number | null;
};

export type Voucher = {
  promotionVoucherId: number;
  promotionId: number;
  voucherName: string;
  voucherCode: string;
  description: string | null;
  startedAt: string;
  endedAt: string | null;
  validTimeDays: string | null;
  isActive: boolean;
  usedCount: number;
  assignedCount: number;
  // Khách tự lưu: bật / số lượt lưu tối đa (0 = không giới hạn) / đã lưu
  isClaimable: boolean;
  claimLimit: number;
  claimedCount: number;
};

export type VoucherHolder = {
  userVoucherId: number;
  userId: number;
  username: string;
  issuedAt: string;
  expiredAt: string | null;
  usedAt: string | null;
  isUsed: boolean;
};

export type Coupon = {
  promotionCouponId: number;
  promotionId: number;
  code: string;
  usageLimit: number | null;
  usedCount: number;
  description: string | null;
  startedAt: string;
  endedAt: string | null;
  isActive: boolean;
};

export type Campaign = {
  campaignId: number;
  title: string;
  description: string | null;
  summaryContent: string;
  isActive: boolean;
  startedAt: string | null;
  endedAt: string | null;
};

export type CampaignDetail = Campaign & {
  promotions: PromotionSummary[];
  images: { imageId: number; imageUrl: string; title: string; description: string | null; uploadedAt: string }[];
};

export type Rank = {
  rankId: number;
  rankName: string;
  requiredPoints: number;
  expirationDays: number | null;
  isActive: boolean;
};

const PROMOTIONS = ["admin-promotions"] as const;
const VOUCHERS = ["admin-vouchers"] as const;
const COUPONS = ["admin-coupons"] as const;
const CAMPAIGNS = ["admin-campaigns"] as const;
const RANKS = ["admin-ranks"] as const;

// ---------- Khuyến mãi ----------
export type PromotionQuery = { search?: string; active?: boolean; userApplied?: boolean; page: number };

export function useAdminPromotions(query: PromotionQuery) {
  return useQuery({
    queryKey: [...PROMOTIONS, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/promotions", {
          params: {
            query: {
              Search: query.search || undefined,
              IsActive: query.active,
              IsUserAppliedPromotion: query.userApplied,
              SortBy: "CreatedAt",
              Descending: true,
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<PromotionSummary>,
    placeholderData: keepPreviousData,
  });
}

export function useAdminPromotion(id: number, enabled = true) {
  return useQuery({
    queryKey: [...PROMOTIONS, "detail", id],
    enabled,
    queryFn: async () =>
      (await api.GET("/api/promotions/{id}", { params: { path: { id } } })).data as unknown as PromotionDetail,
  });
}

type PromotionPayload = ReturnType<typeof toPromotionPayload>;

export function usePromotionMutations() {
  const queryClient = useQueryClient();
  const done = () => queryClient.invalidateQueries({ queryKey: PROMOTIONS });
  return {
    create: useMutation({
      mutationFn: async (body: PromotionPayload) =>
        (await api.POST("/api/promotions", { body: body as never })).data as unknown as { promotionId: number },
      onSuccess: done,
    }),
    update: useMutation({
      mutationFn: async ({ id, body }: { id: number; body: PromotionPayload }) =>
        void (await api.PATCH("/api/promotions/{id}", { params: { path: { id } }, body: body as never })),
      onSuccess: done,
    }),
    toggle: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) =>
        void (active
          ? await api.PATCH("/api/promotions/{id}/activate", { params: { path: { id } } })
          : await api.PATCH("/api/promotions/{id}/deactivate", { params: { path: { id } } })),
      onSuccess: done,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => void (await api.DELETE("/api/promotions/{id}", { params: { path: { id } } })),
      onSuccess: done,
    }),
  };
}

// ---------- Voucher (cấp cho từng khách) ----------
export function useAdminVouchers(query: { search?: string; page: number }) {
  return useQuery({
    queryKey: [...VOUCHERS, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/vouchers", {
          params: { query: { Search: query.search || undefined, CurrentPage: query.page, PageSize: 20 } },
        })
      ).data as unknown as PagedResult<Voucher>,
    placeholderData: keepPreviousData,
  });
}

export function usePromotionVouchers(promotionId: number) {
  return useQuery({
    queryKey: [...VOUCHERS, "promotion", promotionId],
    queryFn: async () =>
      ((await api.GET("/api/promotions/{id}/vouchers", { params: { path: { id: promotionId } } })).data ??
        []) as unknown as Voucher[],
  });
}

export function useVoucherHolders(voucherId: number, enabled: boolean) {
  return useQuery({
    queryKey: [...VOUCHERS, "holders", voucherId],
    enabled,
    queryFn: async () =>
      ((await api.GET("/api/vouchers/{id}/users", { params: { path: { id: voucherId } } })).data ??
        []) as unknown as VoucherHolder[],
  });
}

export type VoucherInput = {
  promotionId: number;
  voucherName: string;
  voucherCode: string;
  description: string | null;
  startedAt: string;
  endedAt: string | null;
  // TimeSpan của backend: "d.00:00:00"
  validTimeDays: string | null;
  isActive: boolean;
  usageLimit: number;
  // Khách tự lưu ở trang ưu đãi; số lượt lưu tối đa, 0 = không giới hạn
  isClaimable: boolean;
  claimLimit: number;
};

export function useVoucherMutations() {
  const queryClient = useQueryClient();
  const done = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: VOUCHERS }),
      queryClient.invalidateQueries({ queryKey: PROMOTIONS }),
    ]);
  return {
    create: useMutation({
      mutationFn: async (body: VoucherInput) => void (await api.POST("/api/vouchers", { body: body as never })),
      onSuccess: done,
    }),
    update: useMutation({
      mutationFn: async ({ id, body }: { id: number; body: Omit<VoucherInput, "promotionId" | "usageLimit"> }) =>
        void (await api.PATCH("/api/vouchers/{id}", { params: { path: { id } }, body: body as never })),
      onSuccess: done,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => void (await api.DELETE("/api/vouchers/{id}", { params: { path: { id } } })),
      onSuccess: done,
    }),
    assign: useMutation({
      mutationFn: async ({ userId, voucherId }: { userId: number; voucherId: number }) =>
        void (await api.POST("/api/users/{userId}/vouchers/{voucherId}", { params: { path: { userId, voucherId } } })),
      onSuccess: done,
    }),
    unassign: useMutation({
      mutationFn: async ({ userId, voucherId }: { userId: number; voucherId: number }) =>
        void (await api.DELETE("/api/users/{userId}/vouchers/{voucherId}", {
          params: { path: { userId, voucherId } },
        })),
      onSuccess: done,
    }),
  };
}

// ---------- Coupon (mã công khai, ai có mã cũng dùng) ----------
export function useAdminCoupons(query: { search?: string; page: number }) {
  return useQuery({
    queryKey: [...COUPONS, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/coupons", {
          params: { query: { Search: query.search || undefined, CurrentPage: query.page, PageSize: 20 } },
        })
      ).data as unknown as PagedResult<Coupon>,
    placeholderData: keepPreviousData,
  });
}

export function usePromotionCoupons(promotionId: number) {
  return useQuery({
    queryKey: [...COUPONS, "promotion", promotionId],
    queryFn: async () =>
      ((await api.GET("/api/promotions/{id}/coupons", { params: { path: { id: promotionId } } })).data ??
        []) as unknown as Coupon[],
  });
}

export type CouponInput = {
  promotionId: number;
  code: string;
  usageLimit: number | null;
  description: string | null;
  startedAt: string;
  endedAt: string | null;
  isActive: boolean;
};

export function useCouponMutations() {
  const queryClient = useQueryClient();
  const done = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: COUPONS }),
      queryClient.invalidateQueries({ queryKey: PROMOTIONS }),
    ]);
  return {
    create: useMutation({
      mutationFn: async (body: CouponInput) => void (await api.POST("/api/coupons", { body: body as never })),
      onSuccess: done,
    }),
    update: useMutation({
      mutationFn: async ({ id, body }: { id: number; body: CouponInput }) =>
        void (await api.PATCH("/api/coupons/{id}", {
          params: { path: { id } },
          body: { ...body, promotionCouponId: id } as never,
        })),
      onSuccess: done,
    }),
    toggle: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) =>
        void (active
          ? await api.PATCH("/api/coupons/{id}/activate", { params: { path: { id } } })
          : await api.PATCH("/api/coupons/{id}/deactivate", { params: { path: { id } } })),
      onSuccess: done,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => void (await api.DELETE("/api/coupons/{id}", { params: { path: { id } } })),
      onSuccess: done,
    }),
  };
}

// ---------- Chiến dịch (gom khuyến mãi + ảnh banner) ----------
export function useAdminCampaigns(page: number) {
  return useQuery({
    queryKey: [...CAMPAIGNS, "list", page],
    queryFn: async () =>
      (await api.GET("/api/Campaigns", { params: { query: { CurrentPage: page, PageSize: 20 } } }))
        .data as unknown as PagedResult<Campaign>,
    placeholderData: keepPreviousData,
  });
}

export function useAdminCampaign(id: number) {
  return useQuery({
    queryKey: [...CAMPAIGNS, "detail", id],
    queryFn: async () =>
      (await api.GET("/api/Campaigns/{id}", { params: { path: { id } } })).data as unknown as CampaignDetail,
  });
}

export type CampaignInput = {
  title: string;
  description: string | null;
  summaryContent: string;
  startedAt: string | null;
  endedAt: string | null;
};

export function useCampaignMutations() {
  const queryClient = useQueryClient();
  const done = () => queryClient.invalidateQueries({ queryKey: CAMPAIGNS });
  return {
    create: useMutation({
      mutationFn: async (body: CampaignInput) =>
        (await api.POST("/api/Campaigns", { body: { ...body, isActive: true } as never })).data as unknown as Campaign,
      onSuccess: done,
    }),
    update: useMutation({
      mutationFn: async ({ id, body }: { id: number; body: CampaignInput }) =>
        void (await api.PATCH("/api/Campaigns/{id}", {
          params: { path: { id } },
          body: { ...body, campaignId: id } as never,
        })),
      onSuccess: done,
    }),
    toggle: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) =>
        void (active
          ? await api.PATCH("/api/Campaigns/{id}/activate", { params: { path: { id } } })
          : await api.PATCH("/api/Campaigns/{id}/deactivate", { params: { path: { id } } })),
      onSuccess: done,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => void (await api.DELETE("/api/Campaigns/{id}", { params: { path: { id } } })),
      onSuccess: done,
    }),
    addPromotion: useMutation({
      mutationFn: async ({ id, promotionId }: { id: number; promotionId: number }) =>
        void (await api.POST("/api/Campaigns/{id}/promotions/{promotionId}", {
          params: { path: { id, promotionId } },
        })),
      onSuccess: done,
    }),
    removePromotion: useMutation({
      mutationFn: async ({ id, promotionId }: { id: number; promotionId: number }) =>
        void (await api.DELETE("/api/Campaigns/{id}/promotions/{promotionId}", {
          params: { path: { id, promotionId } },
        })),
      onSuccess: done,
    }),
    // AddCampaignImageDto: một ảnh mỗi lần (Image) + tiêu đề tùy chọn; ảnh lên Cloudinary thật
    uploadImage: useMutation({
      mutationFn: async ({ id, file, title }: { id: number; file: File; title: string | null }) => {
        const form = new FormData();
        form.append("Image", file);
        if (title) form.append("ImageTitle", title);
        await postForm(`/api/Campaigns/${id}/images`, form);
      },
      onSuccess: done,
    }),
    removeImage: useMutation({
      mutationFn: async ({ id, imageId }: { id: number; imageId: number }) =>
        void (await api.DELETE("/api/Campaigns/{id}/images/{imageId}", { params: { path: { id, imageId } } })),
      onSuccess: done,
    }),
  };
}

// ---------- Hạng thành viên ----------
export function useAdminRanks() {
  return useQuery({
    queryKey: RANKS,
    queryFn: async () => ((await api.GET("/api/ranks")).data ?? []) as unknown as Rank[],
  });
}

export type RankInput = { rankName: string; requiredPoints: number; expirationDays: number | null };

export function useRankMutations() {
  const queryClient = useQueryClient();
  const done = () => queryClient.invalidateQueries({ queryKey: RANKS });
  return {
    save: useMutation({
      mutationFn: async ({ id, body }: { id: number | null; body: RankInput }) =>
        void (id === null
          ? await api.POST("/api/ranks", { body: body as never })
          : await api.PATCH("/api/ranks/{id}", { params: { path: { id } }, body: body as never })),
      onSuccess: done,
    }),
    toggle: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) =>
        void (active
          ? await api.PATCH("/api/ranks/{id}/activate", { params: { path: { id } } })
          : await api.PATCH("/api/ranks/{id}/deactivate", { params: { path: { id } } })),
      onSuccess: done,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => void (await api.DELETE("/api/ranks/{id}", { params: { path: { id } } })),
      onSuccess: done,
    }),
  };
}
