import { Alert } from "@/components/ui/feedback";

// Bản demo: hiện tài khoản thử trên trang đăng nhập để người xem vào ngay (chỉ khi NEXT_PUBLIC_DEMO_MODE=true).
// Giá trị đặt trên nơi deploy, không nằm trong code: NEXT_PUBLIC_DEMO_CUSTOMER="minh / <mật khẩu>",
// NEXT_PUBLIC_DEMO_ADMIN="admin / <mật khẩu>". Không đặt biến nào → không hiện gì.
export function DemoAccounts() {
  if (process.env.NEXT_PUBLIC_DEMO_MODE !== "true") return null;

  const accounts = [
    { label: "Khách hàng", value: process.env.NEXT_PUBLIC_DEMO_CUSTOMER },
    { label: "Quản trị", value: process.env.NEXT_PUBLIC_DEMO_ADMIN },
  ].filter((account): account is { label: string; value: string } => Boolean(account.value?.trim()));

  if (accounts.length === 0) return null;

  return (
    <Alert title="Tài khoản demo" className="mb-4">
      <ul className="space-y-0.5">
        {accounts.map((account) => (
          <li key={account.label}>
            {account.label}: <span className="font-mono text-foreground">{account.value}</span>
          </li>
        ))}
      </ul>
    </Alert>
  );
}
