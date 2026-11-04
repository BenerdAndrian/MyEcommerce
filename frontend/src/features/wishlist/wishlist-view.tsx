"use client";

import { Heart, X } from "lucide-react";
import Link from "next/link";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney } from "@/lib/format";
import { useToggleWishlist, useWishlist, type WishlistItem } from "./wishlist-api";

// Trang "Yêu thích" trong khu tài khoản: lưới sản phẩm đã lưu, bỏ từng sản phẩm, bấm vào để mua
export function WishlistView() {
  const wishlist = useWishlist();
  const remove = useToggleWishlist();

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Yêu thích</h1>
      </header>

      {remove.isError ? <Alert tone="danger" title={errorMessage(remove.error)} /> : null}

      {wishlist.isPending ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {[0, 1, 2].map((key) => (
            <Skeleton key={key} className="aspect-[4/5]" />
          ))}
        </div>
      ) : wishlist.isError ? (
        <Alert tone="danger" title={errorMessage(wishlist.error)} />
      ) : wishlist.data.length === 0 ? (
        <EmptyState
          icon={Heart}
          title="Chưa có sản phẩm yêu thích"
          description="Bấm “Yêu thích” ở trang sản phẩm để lưu lại xem sau."
          action={
            <Button asChild>
              <Link href="/products">Xem sản phẩm</Link>
            </Button>
          }
        />
      ) : (
        <ul className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {wishlist.data.map((item) => (
            <li key={item.productId}>
              <WishlistCard
                item={item}
                removing={remove.isPending && remove.variables?.productId === item.productId}
                onRemove={() => remove.mutate({ productId: item.productId, add: false })}
              />
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function WishlistCard({ item, removing, onRemove }: { item: WishlistItem; removing: boolean; onRemove: () => void }) {
  const href = `/products/${item.productId}`;
  return (
    <article className="group relative overflow-hidden rounded-2xl border border-border bg-card">
      <Link href={href} className="block">
        <ProductImage
          src={item.primaryImage}
          alt={item.productName}
          sizes="(min-width: 1280px) 25vw, (min-width: 640px) 40vw, 90vw"
          className="aspect-[4/3]"
        />
      </Link>
      <Button
        variant="light"
        size="icon"
        className="absolute right-3 top-3"
        aria-label={`Bỏ ${item.productName} khỏi yêu thích`}
        loading={removing}
        onClick={onRemove}
      >
        <X />
      </Button>
      <div className="space-y-1 p-4">
        <Link href={href} className="line-clamp-2 font-semibold underline-offset-4 hover:underline">
          {item.productName}
        </Link>
        <p className="text-sm font-bold tabular-nums">
          {item.maxPrice > item.minPrice ? `Từ ${formatMoney(item.minPrice)}` : formatMoney(item.minPrice)}
        </p>
      </div>
    </article>
  );
}
