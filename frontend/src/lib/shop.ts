// Tên cửa hàng hiển thị: mỗi shop dùng nền tảng đặt riêng bằng NEXT_PUBLIC_SHOP_NAME (không viết cứng tên thương hiệu)
export const shopName = process.env.NEXT_PUBLIC_SHOP_NAME?.trim() || "Cửa hàng";
