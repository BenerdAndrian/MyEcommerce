import type { Metadata } from "next";
import { AccountOverview } from "@/features/account/account-overview";

export const metadata: Metadata = { title: "Tài khoản" };

export default function AccountPage() {
  return <AccountOverview />;
}
