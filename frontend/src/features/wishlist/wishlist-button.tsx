"use client";

import { Heart } from "lucide-react";
import { Button } from "@/components/ui/button";
import { useSession } from "@/features/auth/session-context";
import type { ProductSummary } from "@/features/catalog/types";
import { bumpUnseen, dropUnseen } from "@/features/layout/unseen-badges";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { guestWishlist, toggleGuestWishlist } from "./guest-wishlist";
import { isInWishlist, useToggleWishlist, useWishlist } from "./wishlist-api";

// Nút tim: thêm / bỏ sản phẩm khỏi danh sách yêu thích.
// Chưa đăng nhập → lưu trên trình duyệt (GuestSync chuyển vào tài khoản sau khi đăng nhập).
export function WishlistButton({ product, className }: { product: ProductSummary; className?: string }) {
  const { user } = useSession();
  const wishlist = useWishlist();
  const toggle = useToggleWishlist();
  const guestItems = guestWishlist.use();
  const productId = product.productID;
  const saved = user ? isInWishlist(wishlist.data, productId) : isInWishlist(guestItems, productId);

  const changed = (added: boolean) => (added ? bumpUnseen("wishlist") : dropUnseen("wishlist"));

  return (
    <div className={cn("space-y-1", className)}>
      <Button
        variant="outline"
        size="lg"
        aria-pressed={saved}
        loading={toggle.isPending}
        disabled={user !== null && wishlist.isPending}
        onClick={() => {
          if (!user) {
            guestWishlist.set((items) =>
              toggleGuestWishlist(items, {
                productId,
                productName: product.productName,
                primaryImage: product.primaryImageUrl,
                minPrice: product.minPrice,
                maxPrice: product.maxPrice,
                description: product.description,
              }),
            );
            changed(!saved);
            return;
          }
          toggle.mutate({ productId, add: !saved }, { onSuccess: () => changed(!saved) });
        }}
      >
        <Heart className={cn(saved && "fill-current text-danger")} />
        {saved ? "Đã yêu thích" : "Yêu thích"}
      </Button>
      {toggle.isError ? <p className="text-xs text-danger">{errorMessage(toggle.error)}</p> : null}
    </div>
  );
}
