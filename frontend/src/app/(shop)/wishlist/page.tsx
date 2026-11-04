import type { Metadata } from "next";
import { WishlistView } from "@/features/wishlist/wishlist-view";

export const metadata: Metadata = { title: "Yêu thích" };

// Yêu thích cho khách chưa đăng nhập (lưu trên trình duyệt); đã đăng nhập thì cùng danh sách như /account/wishlist
export default function GuestWishlistPage() {
  return (
    <div className="mx-auto max-w-7xl px-4 py-10">
      <WishlistView />
    </div>
  );
}
