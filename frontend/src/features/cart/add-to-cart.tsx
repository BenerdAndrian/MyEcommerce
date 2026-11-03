"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Minus, Plus, ShoppingBag } from "lucide-react";
import { usePathname, useRouter } from "next/navigation";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";

export const CART_QUERY_KEY = ["cart"] as const;
const MAX_QUANTITY = 99;

// Thêm biến thể đang chọn vào giỏ (POST /api/Cart/items, chỉ tài khoản khách hàng).
// Chưa đăng nhập → sang trang đăng nhập rồi quay lại đúng sản phẩm.
export function AddToCart({ variantId, disabled }: { variantId: number | null; disabled?: boolean }) {
  const { user } = useSession();
  const router = useRouter();
  const pathname = usePathname();
  const queryClient = useQueryClient();
  const [quantity, setQuantity] = useState(1);

  const add = useMutation({
    mutationFn: async () => {
      await api.POST("/api/Cart/items", { body: { productVariantId: variantId!, quantity } });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY }),
  });

  const staffOnly = user !== null && !hasRole(user.roles, "Customer");
  const canAdd = variantId !== null && !disabled && !staffOnly;

  return (
    <div className="space-y-3">
      <div className="flex gap-3">
        <div className="flex items-center rounded-full border border-border bg-card">
          <button
            type="button"
            aria-label="Giảm số lượng"
            className="flex size-12 items-center justify-center disabled:opacity-30"
            disabled={quantity <= 1}
            onClick={() => setQuantity((value) => Math.max(1, value - 1))}
          >
            <Minus className="size-4" />
          </button>
          <span className="w-8 text-center font-semibold tabular-nums" aria-live="polite">
            {quantity}
          </span>
          <button
            type="button"
            aria-label="Tăng số lượng"
            className="flex size-12 items-center justify-center disabled:opacity-30"
            disabled={quantity >= MAX_QUANTITY}
            onClick={() => setQuantity((value) => Math.min(MAX_QUANTITY, value + 1))}
          >
            <Plus className="size-4" />
          </button>
        </div>
        <Button
          size="lg"
          className="flex-1"
          disabled={!canAdd}
          loading={add.isPending}
          onClick={() => {
            if (!user) {
              router.push(`/login?next=${encodeURIComponent(pathname)}`);
              return;
            }
            add.reset();
            add.mutate();
          }}
        >
          <ShoppingBag /> {disabled ? "Tạm hết hàng" : "Thêm vào giỏ"}
        </Button>
      </div>
      {staffOnly ? (
        <p className="text-xs text-muted-foreground">Tài khoản nhân viên không mua hàng trên cửa hàng.</p>
      ) : null}
      {add.isSuccess ? <Alert tone="success" title={`Đã thêm ${quantity} sản phẩm vào giỏ hàng.`} /> : null}
      {add.isError ? <Alert tone="danger" title={errorMessage(add.error)} /> : null}
    </div>
  );
}
