"use client";

import { Heart, X } from "lucide-react";
import Link from "next/link";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { useSession } from "@/features/auth/session-context";
import { useMarkSeen } from "@/features/layout/unseen-badges";
import { formatMoney } from "@/lib/format";
import { guestWishlist } from "./guest-wishlist";
import { useToggleWishlist, useWishlist, type WishlistItem } from "./wishlist-api";

// Trang "Yêu thích": lưới sản phẩm đã lưu, bỏ từng sản phẩm, bấm vào để mua.
// Đã đăng nhập: danh sách ở backend; chưa đăng nhập: danh sách lưu trên trình duyệt. Mở trang = đã xem (xóa số đỏ).
export function WishlistView() {
  const { user, isLoading } = useSession();
  const serverList = useWishlist();
  const remove = useToggleWishlist();
  const guestItems = guestWishlist.use();
  useMarkSeen("wishlist");
  const isGuest = !isLoading && user === null;
  // Cùng hình dạng với useQuery để phần hiển thị bên dưới dùng chung
  const wishlist = isGuest
    ? ({ isPending: false, isError: false, error: null, data: guestItems } as const)
    : serverList;

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">{isGuest ? "Mua sắm" : "Tài khoản"}</p>
        <h1 className="display text-4xl">Yêu thích</h1>
      </header>

      {remove.isError ? <Alert tone="danger" title={errorMessage(remove.error)} /> : null}

      {isGuest && guestItems.length > 0 ? (
        <Alert tone="info" title="Danh sách đang lưu trên trình duyệt này.">
          Đăng nhập để lưu vào tài khoản và xem trên mọi thiết bị.
        </Alert>
      ) : null}

      {isLoading || wishlist.isPending ? (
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
                onRemove={() =>
                  isGuest
                    ? guestWishlist.set((items) => items.filter((entry) => entry.productId !== item.productId))
                    : remove.mutate({ productId: item.productId, add: false })
                }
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
