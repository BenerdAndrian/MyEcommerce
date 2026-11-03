"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Lock } from "lucide-react";
import { useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { CART_QUERY_KEY } from "@/features/cart/cart-api";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import type { CheckoutSession, PlaceOrderResult } from "./types";

// Đặt đơn từ phiên checkout. Backend kiểm lại toàn bộ (giá, tồn, phí ship); có thay đổi thì báo lỗi, không tự đổi giá.
// Thanh toán online → chuyển sang cổng (VNPay); không online (COD) → trang kết quả đơn.
export function PlaceOrderButton({ session }: { session: CheckoutSession }) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const place = useMutation({
    mutationFn: async () =>
      (await api.POST("/api/Order", { body: { checkoutSessionId: session.checkoutSessionId } }))
        .data as unknown as PlaceOrderResult,
    onSuccess: (result) => {
      // Dòng giỏ đã đặt bị backend xóa → tải lại giỏ
      queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY });
      if (result.paymentUrl) {
        window.location.assign(result.paymentUrl);
        return;
      }
      router.push(`/checkout/result?order=${result.orderId}`);
    },
  });

  const payment = session.paymentMethods.find((method) => method.paymentMethodId === session.paymentMethodId);
  const canPlace = Boolean(session.userAddress) && payment?.isAvailable !== false;

  return (
    <div className="space-y-3">
      <Button
        variant="accent"
        size="lg"
        className="w-full"
        disabled={!canPlace}
        // Đã chuyển sang cổng thanh toán thì giữ trạng thái chờ, không cho bấm lần hai
        loading={place.isPending || (place.isSuccess && Boolean(place.data?.paymentUrl))}
        onClick={() => place.mutate()}
      >
        <Lock /> {payment?.isOnline ? `Đặt hàng và thanh toán qua ${payment.name}` : "Đặt hàng"}
      </Button>
      {place.isError ? <p className="text-sm text-accent">{errorMessage(place.error)}</p> : null}
    </div>
  );
}
