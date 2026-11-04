"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { toApiError } from "@/lib/api/errors";

// Đánh giá sao + bình luận của sản phẩm. Chỉ người đã mua (đơn hoàn tất, chưa trả hết) mới đánh giá / bình luận được;
// shop (Admin) bình luận với tư cách cửa hàng. Backend kiểm hết; frontend hiện lỗi backend trả về.

export type ProductRating = {
  ratingID: number;
  productID: number;
  score: number;
  username: string;
  avatarUrl: string | null;
  createdAt: string;
  updatedAt: string | null;
};

export type ProductComment = {
  commentId: number;
  productId: number;
  userName: string;
  isShopComment: boolean;
  content: string;
  likeCount: number;
  imageCount: number;
  createdAt: string;
  updatedAt: string | null;
  parentCommentId: number | null;
  replyCount: number;
  replies: ProductComment[];
};

// Tóm tắt sao: trung bình (1 chữ số thập phân), tổng, số lượt theo từng mức 5 → 1
export function ratingSummary(ratings: Pick<ProductRating, "score">[]) {
  const counts = [5, 4, 3, 2, 1].map((star) => ({ star, count: ratings.filter((r) => r.score === star).length }));
  const total = ratings.length;
  const average = total === 0 ? 0 : Math.round((ratings.reduce((sum, r) => sum + r.score, 0) / total) * 10) / 10;
  return { average, total, counts };
}

const ratingsKey = (productId: number) => ["products", productId, "ratings"] as const;
const commentsKey = (productId: number) => ["products", productId, "comments"] as const;

export function useProductRatings(productId: number) {
  return useQuery({
    queryKey: ratingsKey(productId),
    queryFn: async () =>
      ((await api.GET("/api/products/{productId}/ratings", { params: { path: { productId } } })).data ?? []) as unknown as ProductRating[],
  });
}

export function useProductComments(productId: number) {
  return useQuery({
    queryKey: commentsKey(productId),
    queryFn: async () =>
      ((await api.GET("/api/products/{productId}/comments", { params: { path: { productId } } })).data ?? []) as unknown as ProductComment[],
  });
}

// Ảnh của một bình luận (danh sách chỉ có số ảnh) — đọc chi tiết khi khách mở xem
export function useCommentImages(commentId: number, enabled: boolean) {
  return useQuery({
    queryKey: ["comments", commentId, "images"],
    enabled,
    queryFn: async () =>
      (((await api.GET("/api/comments/{id}", { params: { path: { id: commentId } } })).data as unknown as { images: string[] | null })
        ?.images ?? []) as string[],
  });
}

// Chấm sao: chưa có → tạo, đã có → sửa
export function useRateProduct(productId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ score, existingId }: { score: number; existingId: number | null }) => {
      if (existingId === null) {
        await api.POST("/api/products/{productId}/ratings", { params: { path: { productId } }, body: { score } });
      } else {
        await api.PATCH("/api/ratings/{id}", { params: { path: { id: existingId } }, body: { score } });
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ratingsKey(productId) }),
  });
}

// Bình luận / trả lời: multipart (Content + Images[])
async function postForm(path: string, form: FormData) {
  const response = await fetch(`/bff${path}`, { method: "POST", body: form });
  if (!response.ok) throw toApiError(response.status, await response.json().catch(() => null));
}

export function commentFormData(content: string, images: File[]): FormData {
  const form = new FormData();
  form.append("Content", content.trim());
  for (const image of images) form.append("Images", image);
  return form;
}

export function useCommentActions(productId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      action:
        | { kind: "create"; content: string; images: File[] }
        | { kind: "reply"; parentId: number; content: string }
        | { kind: "delete"; commentId: number }
        | { kind: "like"; commentId: number },
    ) => {
      switch (action.kind) {
        case "create":
          return postForm(`/api/products/${productId}/comments`, commentFormData(action.content, action.images));
        case "reply":
          return postForm(`/api/comments/${action.parentId}/replies`, commentFormData(action.content, []));
        case "delete":
          await api.DELETE("/api/comments/{id}", { params: { path: { id: action.commentId } } });
          return;
        case "like":
          await api.POST("/api/comments/{id}/like", { params: { path: { id: action.commentId } } });
          return;
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: commentsKey(productId) }),
  });
}
