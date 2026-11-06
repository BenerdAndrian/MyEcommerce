import type { Metadata } from "next";
import { ClaimableVouchers } from "@/features/vouchers/claimable-vouchers";

export const metadata: Metadata = { title: "Kho voucher" };

// Trang công khai: voucher shop đang phát, khách đăng nhập bấm "Lưu" để đưa vào ví
export default function ClaimableVouchersPage() {
  return (
    <div className="mx-auto max-w-5xl space-y-6 px-4 py-10">
      <header className="space-y-2">
        <p className="eyebrow">Ưu đãi</p>
        <h1 className="display text-4xl">Kho voucher</h1>
        <p className="text-sm text-muted-foreground">Lưu voucher vào ví, rồi chọn ở bước thanh toán. Mỗi tài khoản lưu một lần.</p>
      </header>
      <ClaimableVouchers title="Đang phát" />
      <p className="text-sm text-muted-foreground">Hết voucher đang phát thì trang này để trống; quay lại sau nhé.</p>
    </div>
  );
}
