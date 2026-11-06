"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { createContext, useContext } from "react";
import { Badge } from "@/components/ui/feedback";
import { api } from "@/lib/api/client";
import { formatDateTime } from "@/lib/format";
import {
  offerBadges,
  offerConditions,
  offerQuantityHint,
  offerReward,
  visibleOffers,
  type ProductOffer,
} from "./offer-rules";

const emptyOffers = { offers: new Map<number, ProductOffer[]>(), checkedAt: 0 };
const OffersContext = createContext(emptyOffers);
const MAX_PRODUCTS = 60; // Giới hạn API product-offers, không phải cấu hình nghiệp vụ.

// Một lần đọc cho cả lưới, không gọi riêng theo từng thẻ. Lỗi ưu đãi không chặn xem/mua sản phẩm.
export function ProductOffersProvider({ productIds, children }: { productIds: number[]; children: React.ReactNode }) {
  const ids = [...new Set(productIds)].sort((a, b) => a - b);
  const query = useQuery({
    queryKey: ["product-offers", ids],
    enabled: ids.length > 0,
    queryFn: async ({ signal }) => {
      const batches = Array.from({ length: Math.ceil(ids.length / MAX_PRODUCTS) }, (_, i) =>
        ids.slice(i * MAX_PRODUCTS, (i + 1) * MAX_PRODUCTS),
      );
      const results = await Promise.all(
        batches.map(
          async (productIds) =>
            (await api.GET("/api/promotions/product-offers", { params: { query: { productIds } }, signal })).data ?? [],
        ),
      );
      return new Map(results.flat().map((row) => [row.productId!, row.offers ?? []]));
    },
    refetchInterval: 60_000,
  });
  // Thời điểm nhận dữ liệu do Query quản lý; không đọc đồng hồ trong render/prerender.
  const snapshot = query.data && !query.isError ? { offers: query.data, checkedAt: query.dataUpdatedAt } : emptyOffers;
  return <OffersContext value={snapshot}>{children}</OffersContext>;
}

export function ProductOfferBadges({ productId }: { productId: number }) {
  const snapshot = useContext(OffersContext);
  const offers = visibleOffers(snapshot.offers.get(productId) ?? [], undefined, snapshot.checkedAt);
  const labels = offerBadges(offers);
  if (!labels.length) return null;
  return (
    <Link href={`/products/${productId}`} className="flex flex-wrap gap-1.5" aria-label="Xem điều kiện ưu đãi">
      {labels.map((label) => (
        <Badge key={label} tone="accent">
          {label}
        </Badge>
      ))}
      <span className="w-full text-xs text-muted-foreground">Xem điều kiện ưu đãi</span>
    </Link>
  );
}

export function ProductOffers({
  productId,
  variantId,
  quantity,
}: {
  productId: number;
  variantId: number | null;
  quantity: number;
}) {
  const snapshot = useContext(OffersContext);
  const offers = visibleOffers(snapshot.offers.get(productId) ?? [], variantId, snapshot.checkedAt);
  if (!offers.length) return null;
  return (
    <section className="space-y-3 rounded-2xl border border-border bg-accent/10 p-4" aria-label="Ưu đãi sản phẩm">
      <h3 className="text-sm font-semibold">Ưu đãi đang có</h3>
      <ul className="space-y-3">
        {offers.map((offer) => {
          const hint = variantId === null ? null : offerQuantityHint(offer, quantity);
          return (
            <li key={offer.promotionId} className="space-y-1 text-xs">
              <p className="font-semibold text-sm">{offer.name}</p>
              <p>{(offer.rewards ?? []).map((reward) => offerReward(reward)).join(" · ")}</p>
              <p className="text-muted-foreground">{offerConditions(offer)}</p>
              {hint ? (
                <p className="font-medium" aria-live="polite">
                  {hint}
                </p>
              ) : null}
              {(offer.rewards ?? []).some((reward) => reward.type === 2 && reward.giftRepeatPerMultiple) ? (
                <p>Quà tặng lặp theo bội số điều kiện.</p>
              ) : null}
              {(offer.rewards ?? []).some((reward) => reward.type === 2 && reward.giftMode === 2) ? (
                <p>Hết phiên bản đang mua sẽ chọn phiên bản khác cùng sản phẩm nếu còn hàng.</p>
              ) : null}
              {offer.endsAt ? <p className="text-muted-foreground">Đến {formatDateTime(offer.endsAt)}</p> : null}
            </li>
          );
        })}
      </ul>
      <p className="text-xs text-muted-foreground">Ưu đãi và quà còn hàng được xác nhận tại bước thanh toán.</p>
    </section>
  );
}
