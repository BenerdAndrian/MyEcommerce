import type { Metadata } from "next";
import { AccountSecurity } from "@/features/account/account-security";

export const metadata: Metadata = { title: "Bảo mật tài khoản" };

export default function AccountSecurityPage() {
  return <AccountSecurity />;
}
