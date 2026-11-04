import { ORDER_STATUS, type OrderStatusValue } from "@/features/orders/order-status";
import { PAYMENT_STATUS, type PaymentStatusValue } from "@/features/orders/payment-status";

// Bộ lọc danh sách đơn quản trị trên URL (?q=&status=&payment=&from=&to=&page=). Ngày dạng yyyy-mm-dd (ô date).
export type AdminOrderQuery = {
  search?: string;
  status?: OrderStatusValue;
  paymentStatus?: PaymentStatusValue;
  from?: string;
  to?: string;
  page: number;
};

type Params = { get(name: string): string | null };

const DATE = /^\d{4}-\d{2}-\d{2}$/;

function enumValue<T extends number>(raw: string | null, map: Record<T, unknown>): T | undefined {
  if (raw === null || raw === "") return undefined;
  const value = Number(raw);
  return Number.isInteger(value) && value in map ? (value as T) : undefined;
}

export function parseAdminOrderQuery(params: Params): AdminOrderQuery {
  const page = Number(params.get("page"));
  const from = params.get("from");
  const to = params.get("to");
  return {
    search: params.get("q")?.trim() || undefined,
    status: enumValue<OrderStatusValue>(params.get("status"), ORDER_STATUS),
    paymentStatus: enumValue<PaymentStatusValue>(params.get("payment"), PAYMENT_STATUS),
    from: from && DATE.test(from) ? from : undefined,
    to: to && DATE.test(to) ? to : undefined,
    page: Number.isInteger(page) && page > 0 ? page : 1,
  };
}

// Đổi bộ lọc → về trang 1; giá trị trống không ghi lên URL
export function adminOrdersHref(query: AdminOrderQuery, patch: Partial<AdminOrderQuery>): string {
  const next = { ...query, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (next.search) params.set("q", next.search);
  if (next.status !== undefined) params.set("status", String(next.status));
  if (next.paymentStatus !== undefined) params.set("payment", String(next.paymentStatus));
  if (next.from) params.set("from", next.from);
  if (next.to) params.set("to", next.to);
  if (next.page > 1) params.set("page", String(next.page));
  const text = params.toString();
  return text ? `/admin/orders?${text}` : "/admin/orders";
}
