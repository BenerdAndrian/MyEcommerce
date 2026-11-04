"use client";

import { Heart } from "lucide-react";
import { usePathname, useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { isInWishlist, useToggleWishlist, useWishlist } from "./wishlist-api";

// Nút tim: thêm / bỏ sản phẩm khỏi danh sách yêu thích. Chưa đăng nhập → đăng nhập rồi quay lại đúng trang.
export function WishlistButton({ productId, className }: { productId: number; className?: string }) {
  const { user } = useSession();
  const router = useRouter();
  const pathname = usePathname();
  const wishlist = useWishlist();
  const toggle = useToggleWishlist();
  const saved = isInWishlist(wishlist.data, productId);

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
            router.push(`/login?next=${encodeURIComponent(pathname)}`);
            return;
          }
          toggle.mutate({ productId, add: !saved });
        }}
      >
        <Heart className={cn(saved && "fill-current text-danger")} />
        {saved ? "Đã yêu thích" : "Yêu thích"}
      </Button>
      {toggle.isError ? <p className="text-xs text-danger">{errorMessage(toggle.error)}</p> : null}
    </div>
  );
}
