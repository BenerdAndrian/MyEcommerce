"use client";

import { useMutation, useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleX, Clock } from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  canRetryPayment,
  PAYMENT_STATUS,
  PaymentStatus,
  shouldKeepWaiting,
  type PaymentStatusValue,
} from "./payment-status";

const POLL_INTERVAL_MS = 3_000;
const MAX_WAIT_MS = 90_000;

type OrderPayment = {
  orderID: number;
  totalAmount: number;
  currency: string;
  paymentState: PaymentStatusValue;
  paymentExpiresAt: string | null;
  receiverName: string;
  shippingAddress: string;
  payment: { paymentMethodName: string; isOnline: boolean; status: PaymentStatusValue; paidAt: string | null } | null;
};

// Trang kết quả sau khi đặt đơn / quay về từ cổng thanh toán.
// ⚙️ Không tin tham số trình duyệt mang về: (1) gửi nguyên tham số cho backend kiểm chữ ký và lấy mã đơn,
// (2) đọc trạng thái thanh toán THEO DB (chỉ IPN có chữ ký mới cập nhật), chờ tối đa 90 giây cho IPN tới.
export function PaymentResult() {
  const searchParams = useSearchParams();
  const fromGateway = searchParams.has("vnp_TxnRef");
  const orderParam = Number(searchParams.get("order")) || null;
  const [startedAt] = useState(() => Date.now());

  const gateway = useQuery({
    queryKey: ["vnpay-return", searchParams.toString()],
    enabled: fromGateway,
    staleTime: Infinity,
    queryFn: async () => {
      const query = Object.fromEntries(searchParams.entries());
      return (await api.GET("/api/payments/vnpay/return", { params: { query } as never })).data as unknown as {
        isSignatureValid: boolean;
        orderId: number | null;
        vnPayResponseCode: string | null;
      };
    },
  });

  const orderId = fromGateway ? (gateway.data?.orderId ?? null) : orderParam;
  const order = useQuery({
    queryKey: ["order", orderId, "payment"],
    enabled: orderId !== null,
    queryFn: async () =>
      (await api.GET("/api/Order/me/{orderId}", { params: { path: { orderId: orderId! } } }))
        .data as unknown as OrderPayment,
    refetchInterval: (query) => {
      const data = query.state.data;
      return data && shouldKeepWaiting(data.paymentState, Date.now() - startedAt, MAX_WAIT_MS)
        ? POLL_INTERVAL_MS
        : false;
    },
  });

  const retry = useMutation({
    mutationFn: async (id: number) =>
      (await api.POST("/api/payments/vnpay/{orderId}/payment-url", { params: { path: { orderId: id } } }))
        .data as unknown as { paymentUrl: string },
    onSuccess: (result) => window.location.assign(result.paymentUrl),
  });

  if (gateway.isPending && fromGateway) return <Skeleton className="h-64" />;
  if (fromGateway && (gateway.isError || !gateway.data?.isSignatureValid || !orderId)) {
    return (
      <Alert tone="danger" title="Không xác minh được kết quả thanh toán.">
        Đường dẫn trả về không hợp lệ. Vui lòng xem trạng thái trong mục đơn hàng của bạn.
      </Alert>
    );
  }
  if (!orderId) return <Alert tone="warning" title="Không tìm thấy đơn hàng." />;
  if (order.isPending) return <Skeleton className="h-64" />;
  if (order.isError) return <Alert tone="danger" title={errorMessage(order.error)} />;

  const data = order.data;
  const status = data.paymentState;
  const isOnline = data.payment?.isOnline ?? false;
  // Thời điểm của lần đọc gần nhất (không gọi Date.now() khi render): mỗi lần hỏi lại backend cập nhật giá trị này
  const waiting = shouldKeepWaiting(status, order.dataUpdatedAt - startedAt, MAX_WAIT_MS);
  const view =
    status === PaymentStatus.Paid || (!isOnline && status === PaymentStatus.Pending)
      ? {
          icon: CircleCheck,
          tone: "text-success",
          title: "Đặt hàng thành công",
          text: isOnline ? "Cửa hàng đã nhận được thanh toán của bạn." : "Bạn sẽ thanh toán khi nhận hàng.",
        }
      : status === PaymentStatus.Pending
        ? {
            icon: Clock,
            tone: "text-warning",
            title: waiting ? "Đang chờ xác nhận thanh toán" : "Chưa nhận được xác nhận thanh toán",
            text: waiting
              ? "Cổng thanh toán đang gửi kết quả về cửa hàng, thường chỉ mất vài giây."
              : "Nếu bạn đã thanh toán, trạng thái sẽ tự cập nhật trong đơn hàng. Nếu chưa, bạn có thể thanh toán lại.",
          }
        : {
            icon: CircleX,
            tone: "text-danger",
            title: "Thanh toán không thành công",
            text: "Đơn hàng chưa được thanh toán. Bạn có thể thử lại nếu đơn còn trong thời gian giữ.",
          };
  const Icon = view.icon;

  return (
    <div className="mx-auto max-w-xl space-y-6 rounded-3xl border border-border bg-card p-8 text-center">
      <Icon className={`mx-auto size-14 ${view.tone} ${waiting ? "animate-pulse" : ""}`} />
      <div className="space-y-2">
        <h2 className="display text-3xl">{view.title}</h2>
        <p className="text-sm text-muted-foreground">{view.text}</p>
      </div>
      <dl className="space-y-2 rounded-2xl bg-muted p-4 text-left text-sm">
        <Row label="Mã đơn" value={`#${data.orderID}`} />
        <Row label="Tổng tiền" value={formatMoney(data.totalAmount, data.currency)} />
        <Row label="Thanh toán" value={data.payment?.paymentMethodName ?? "—"} />
        <div className="flex justify-between gap-4">
          <dt className="text-muted-foreground">Trạng thái</dt>
          <dd>
            <StatusBadge value={status} map={PAYMENT_STATUS} />
          </dd>
        </div>
        {data.paymentExpiresAt && status === PaymentStatus.Pending && isOnline ? (
          <Row label="Giữ đơn đến" value={formatDateTime(data.paymentExpiresAt)} />
        ) : null}
        <Row label="Giao đến" value={`${data.receiverName}, ${data.shippingAddress}`} />
      </dl>
      {retry.isError ? <Alert tone="danger" title={errorMessage(retry.error)} /> : null}
      <div className="flex flex-wrap justify-center gap-3">
        {!waiting && canRetryPayment(status, isOnline, data.paymentExpiresAt) ? (
          <Button variant="accent" loading={retry.isPending} onClick={() => retry.mutate(data.orderID)}>
            Thanh toán lại
          </Button>
        ) : null}
        <Button asChild variant="outline">
          <Link href="/products">Tiếp tục mua sắm</Link>
        </Button>
      </div>
    </div>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right font-medium">{value}</dd>
    </div>
  );
}
