import type { Metadata } from "next";
import { LoyaltyView } from "@/features/loyalty/loyalty-view";

export const metadata: Metadata = { title: "Thành viên" };

export default function LoyaltyPage() {
  return <LoyaltyView />;
}
