"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Gift } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney } from "@/lib/format";
import { CART_QUERY_KEY } from "./cart-api";
import { AddOnInputType, type AddOnSelection, type CartItem, type ProductAddOnOption } from "./types";

// Dịch vụ kèm theo (gói quà, khắc chữ…) cho một dòng giỏ. Thay cả bộ một lần (PUT items/{id}/addons, rỗng = bỏ hết);
// backend kiểm loại, độ dài chữ, vật tư đủ tồn và tính giá — checkout đọc lại từ giỏ.

export function useProductAddOns(productId: number, quantity: number, enabled: boolean) {
  return useQuery({
    queryKey: ["products", productId, "addons", quantity],
    enabled,
    queryFn: async () =>
      ((await api.GET("/api/products/{productId}/addons", { params: { path: { productId }, query: { quantity } } })).data ??
        []) as unknown as ProductAddOnOption[],
  });
}

// Lựa chọn hiện tại → nội dung gửi lên (bỏ ô chữ trống, bỏ lựa chọn chưa chọn)
export function toSelections(state: Record<number, { on: boolean; choiceId?: number | null; text?: string }>, options: ProductAddOnOption[]): AddOnSelection[] {
  return options.flatMap((option) => {
    const s = state[option.addOnId];
    if (!s?.on) return [];
    if (option.inputType === AddOnInputType.Text) {
      const text = s.text?.trim();
      return text ? [{ addOnId: option.addOnId, text }] : [];
    }
    if (option.inputType === AddOnInputType.Choice) return s.choiceId ? [{ addOnId: option.addOnId, choiceId: s.choiceId }] : [];
    return [{ addOnId: option.addOnId }];
  });
}

export function CartItemAddOns({ item }: { item: CartItem }) {
  const [open, setOpen] = useState(false);
  const queryClient = useQueryClient();
  const options = useProductAddOns(item.productID, item.quantity, open);
  const save = useMutation({
    mutationFn: async (selections: AddOnSelection[]) => {
      await api.PUT("/api/Cart/items/{cartItemId}/addons", { params: { path: { cartItemId: item.cartItemID } }, body: selections });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY });
      setOpen(false);
    },
  });
  const [state, setState] = useState<Record<number, { on: boolean; choiceId?: number | null; text?: string }>>(() =>
    Object.fromEntries(item.addOns.map((a) => [a.addOnId, { on: true, choiceId: a.choiceId, text: a.text ?? "" }])),
  );
  const set = (id: number, patch: Partial<{ on: boolean; choiceId: number | null; text: string }>) =>
    setState((current) => ({ ...current, [id]: { ...(current[id] ?? { on: false }), ...patch } }));

  return (
    <div className="space-y-1 text-xs">
      {item.addOns.length > 0 ? (
        <ul className="space-y-0.5">
          {item.addOns.map((a) => (
            <li key={a.addOnId} className="flex items-center gap-1 text-muted-foreground">
              <Gift className="size-3" />
              {a.name}
              {a.choiceLabel ? `: ${a.choiceLabel}` : ""}
              {a.text ? ` "${a.text}"` : ""} · {formatMoney(a.amount)}
            </li>
          ))}
        </ul>
      ) : null}
      {item.addOnWarning ? <p className="text-warning">{item.addOnWarning}</p> : null}
      <button type="button" className="font-semibold underline-offset-4 hover:underline" onClick={() => setOpen((v) => !v)}>
        {open ? "Đóng" : item.addOns.length > 0 ? "Sửa dịch vụ kèm theo" : "Thêm dịch vụ kèm theo"}
      </button>

      {open ? (
        options.isPending ? (
          <Skeleton className="h-16" />
        ) : (options.data ?? []).length === 0 ? (
          <p className="text-muted-foreground">Sản phẩm này không có dịch vụ kèm theo.</p>
        ) : (
          <div className="space-y-2 rounded-xl border border-border p-3">
            {(options.data ?? []).map((option) => {
              const s = state[option.addOnId];
              return (
                <div key={option.addOnId} className="space-y-1">
                  <label className="flex items-start gap-2">
                    <input
                      type="checkbox"
                      className="mt-0.5"
                      disabled={!option.available}
                      checked={s?.on ?? false}
                      onChange={(e) => set(option.addOnId, { on: e.target.checked })}
                    />
                    <span>
                      <span className="font-semibold">{option.name}</span>
                      {option.inputType !== AddOnInputType.Choice ? ` · ${formatMoney(option.price)}${option.pricingBasis === 0 ? " / sản phẩm" : ""}` : ""}
                      {!option.available ? " · tạm hết" : ""}
                      {option.description ? <span className="block text-muted-foreground">{option.description}</span> : null}
                    </span>
                  </label>
                  {s?.on && option.inputType === AddOnInputType.Text ? (
                    <Input
                      aria-label={`Nội dung ${option.name}`}
                      maxLength={option.maxTextLength ?? undefined}
                      value={s.text ?? ""}
                      onChange={(e) => set(option.addOnId, { text: e.target.value })}
                      placeholder={option.maxTextLength ? `Tối đa ${option.maxTextLength} ký tự` : "Nội dung"}
                    />
                  ) : null}
                  {s?.on && option.inputType === AddOnInputType.Choice ? (
                    <Select
                      aria-label={`Lựa chọn ${option.name}`}
                      value={s.choiceId ?? ""}
                      onChange={(e) => set(option.addOnId, { choiceId: e.target.value ? Number(e.target.value) : null })}
                    >
                      <option value="">— Chọn —</option>
                      {option.choices.map((c) => (
                        <option key={c.choiceId} value={c.choiceId}>
                          {c.label} · {formatMoney(c.price)}
                        </option>
                      ))}
                    </Select>
                  ) : null}
                </div>
              );
            })}
            {save.isError ? <p className="text-danger">{errorMessage(save.error)}</p> : null}
            <Button size="sm" loading={save.isPending} onClick={() => save.mutate(toSelections(state, options.data ?? []))}>
              Lưu dịch vụ
            </Button>
          </div>
        )
      ) : null}
    </div>
  );
}
