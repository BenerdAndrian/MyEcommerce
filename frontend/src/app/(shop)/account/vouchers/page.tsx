import type { Metadata } from "next";
import { VoucherWallet } from "@/features/vouchers/voucher-wallet";

export const metadata: Metadata = { title: "Ví voucher" };

export default function VouchersPage() {
  return <VoucherWallet />;
}
