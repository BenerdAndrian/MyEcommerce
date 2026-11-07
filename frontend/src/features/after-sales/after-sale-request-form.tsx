"use client";

import { ArrowLeft, ImagePlus } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { QuantityStepper } from "@/components/common/quantity-stepper";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Label, Select, Textarea } from "@/components/ui/input";
import { AddressPicker } from "@/features/account/address-picker";
import { useProductVariants } from "@/features/catalog/catalog-client";
import { ProductImage } from "@/features/catalog/product-image";
import { variantLabel } from "@/features/catalog/variant-selection";
import { useMyOrder } from "@/features/orders/orders-api";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatMoney } from "@/lib/format";
import {
  AfterSaleType,
  canRequestAfterSale,
  EXCHANGE_REASONS,
  isCustomerPaidReason,
  RETURN_METHODS,
  RETURN_REASONS,
  ReturnMethod,
  type AfterSaleTypeValue,
  type ReturnMethodValue,
} from "./after-sale-rules";
import { useCreateAfterSale } from "./after-sales-api";

const MAX_IMAGES = 5;

// Gửi yêu cầu đổi / trả cho MỘT sản phẩm của đơn: loại, lý do, số lượng, (đổi: phiên bản muốn nhận), cách gửi trả,
// địa chỉ, ghi chú, ảnh minh chứng. Mọi điều kiện (hạn, số lượng còn trả được, phí gửi trả) do backend quyết định.
export function AfterSaleRequestForm({ orderId, orderItemId }: { orderId: number; orderItemId: number }) {
  const router = useRouter();
  const order = useMyOrder(orderId);
  const create = useCreateAfterSale();
  const item = order.data?.orderItems.find((x) => x.orderItemID === orderItemId) ?? null;
  const variants = useProductVariants(item?.productId ?? null);

  const [type, setType] = useState<AfterSaleTypeValue>(AfterSaleType.Return);
  const [reason, setReason] = useState<number | null>(null);
  const [quantity, setQuantity] = useState(1);
  const [exchangeVariantId, setExchangeVariantId] = useState<number | null>(null);
  const [method, setMethod] = useState<ReturnMethodValue>(ReturnMethod.Carrier);
  const [addressId, setAddressId] = useState<number | null>(null);
  const [note, setNote] = useState("");
  const [images, setImages] = useState<File[]>([]);
  const [payDifference, setPayDifference] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  if (order.isPending) return <Skeleton className="h-96" />;
  if (order.isError) return <Alert tone="danger" title={errorMessage(order.error)} />;
  if (!item) return <Alert tone="danger" title="Không tìm thấy sản phẩm này trong đơn." />;
  if (!canRequestAfterSale(order.data.orderFulfillmentStatus, item)) {
    return (
      <Alert tone="warning" title="Sản phẩm này chưa thể đổi / trả.">
        Chỉ yêu cầu được khi hàng đã giao tới bạn (quà tặng không đổi / trả riêng).
      </Alert>
    );
  }

  const reasons = type === AfterSaleType.Return ? RETURN_REASONS : EXCHANGE_REASONS;
  const customerPaid = reason !== null && isCustomerPaidReason(type, reason);
  const needsAddress = method === ReturnMethod.Carrier || type === AfterSaleType.Exchange;
  const addressTitle =
    method === ReturnMethod.Carrier && type === AfterSaleType.Exchange
      ? "Địa chỉ lấy hàng trả và nhận hàng đổi"
      : method === ReturnMethod.Carrier
        ? "Địa chỉ lấy hàng trả"
        : "Địa chỉ nhận hàng đổi";

  const submit = async () => {
    setFormError(null);
    if (reason === null) return setFormError("Chọn lý do.");
    if (type === AfterSaleType.Exchange && exchangeVariantId === null) return setFormError("Chọn phiên bản muốn đổi sang.");
    if (needsAddress && addressId === null) return setFormError("Chọn địa chỉ.");
    try {
      const created = await create.mutateAsync({
        type,
        orderId,
        orderItemId,
        productVariantId: item.productVariantID,
        quantity,
        reason,
        note,
        images,
        returnMethod: method,
        pickUpAddressId: method === ReturnMethod.Carrier ? addressId : null,
        exchangeVariantId,
        deliveryAddressId: type === AfterSaleType.Exchange ? addressId : null,
        payShippingDifference: payDifference,
      });
      router.push(`/account/returns/${created.afterSaleId}`);
    } catch (error) {
      setFormError(errorMessage(error));
    }
  };

  return (
    <div className="space-y-6">
      <Link
        href={`/account/orders/${orderId}`}
        className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="size-4" /> Đơn #{orderId}
      </Link>
      <header className="space-y-2">
        <p className="eyebrow">Đổi / trả</p>
        <h1 className="display text-4xl">Gửi yêu cầu</h1>
      </header>

      <div className="flex gap-4 rounded-2xl border border-border bg-card p-4">
        <ProductImage src={item.imageUrl} alt={item.productName} sizes="80px" className="size-20 shrink-0 rounded-xl" />
        <div className="min-w-0 space-y-1 text-sm">
          <p className="font-semibold">{item.productName}</p>
          <p className="text-muted-foreground">
            {(item.optionValues ?? []).map((v) => v.value).join(" · ") || item.sku}
          </p>
          <p>
            {formatMoney(item.unitPrice, order.data.currency)} × {item.quantity}
          </p>
        </div>
      </div>

      <section className="space-y-5 rounded-2xl border border-border bg-card p-5">
        <fieldset className="space-y-2">
          <legend className="text-xs font-semibold uppercase tracking-wider">Bạn muốn</legend>
          <div className="flex gap-2">
            {[AfterSaleType.Return, AfterSaleType.Exchange].map((value) => (
              <Choice
                key={value}
                selected={type === value}
                onClick={() => {
                  setType(value);
                  setReason(null);
                }}
              >
                {value === AfterSaleType.Return ? "Trả hàng, hoàn tiền" : "Đổi sang hàng khác"}
              </Choice>
            ))}
          </div>
        </fieldset>

        <div className="space-y-1.5">
          <Label htmlFor="as-reason">Lý do *</Label>
          <Select
            id="as-reason"
            value={reason ?? ""}
            onChange={(e) => setReason(e.target.value === "" ? null : Number(e.target.value))}
          >
            <option value="">— Chọn lý do —</option>
            {reasons.map((r) => (
              <option key={r.value} value={r.value}>
                {r.label}
              </option>
            ))}
          </Select>
          {customerPaid ? (
            <p className="text-xs text-muted-foreground">
              Lý do phía bạn: bạn chịu phí gửi trả (trừ vào tiền hoàn hoặc trả trước), hạn yêu cầu có thể ngắn hơn.
            </p>
          ) : null}
        </div>

        <div className="space-y-1.5">
          <p className="text-xs font-semibold uppercase tracking-wider">Số lượng</p>
          <QuantityStepper value={quantity} onChange={setQuantity} max={item.quantity} />
        </div>

        {type === AfterSaleType.Exchange ? (
          <div className="space-y-1.5">
            <Label htmlFor="as-variant">Đổi sang phiên bản *</Label>
            {variants.isPending ? (
              <Skeleton className="h-11" />
            ) : (
              <Select
                id="as-variant"
                value={exchangeVariantId ?? ""}
                onChange={(e) => setExchangeVariantId(e.target.value === "" ? null : Number(e.target.value))}
              >
                <option value="">— Chọn phiên bản —</option>
                {(variants.data?.variants ?? []).map((v) => (
                  <option key={v.productVariantID} value={v.productVariantID}>
                    {variantLabel(v, variants.data?.options ?? [])} — {formatMoney(v.price, order.data.currency)}
                    {v.productVariantID === item.productVariantID ? " (giống hàng đã mua)" : ""}
                  </option>
                ))}
              </Select>
            )}
            <p className="text-xs text-muted-foreground">
              Hàng đổi đắt hơn: bạn trả thêm phần chênh; rẻ hơn: shop hoàn lại phần chênh. Số tiền chốt sau khi kiểm hàng.
            </p>
          </div>
        ) : null}

        <fieldset className="space-y-2">
          <legend className="text-xs font-semibold uppercase tracking-wider">Cách gửi hàng trả</legend>
          {RETURN_METHODS.map((m) => (
            <Choice key={m.value} selected={method === m.value} onClick={() => setMethod(m.value)} block>
              <span className="block font-semibold">{m.label}</span>
              <span className="block text-xs text-muted-foreground">{m.hint}</span>
            </Choice>
          ))}
        </fieldset>

        {needsAddress ? (
          <div className="space-y-2">
            <p className="text-xs font-semibold uppercase tracking-wider">{addressTitle} *</p>
            <AddressPicker selectedId={addressId} onSelect={(address) => setAddressId(address.addressID)} />
          </div>
        ) : null}

        {type === AfterSaleType.Return && customerPaid && method === ReturnMethod.Carrier ? (
          <label className="flex items-start gap-2 text-sm">
            <input type="checkbox" className="mt-1" checked={payDifference} onChange={(e) => setPayDifference(e.target.checked)} />
            <span>Nếu phí gửi trả cao hơn tiền được hoàn, tôi đồng ý trả trước phần chênh để hãng tới lấy hàng.</span>
          </label>
        ) : null}

        <div className="space-y-1.5">
          <Label htmlFor="as-note">Mô tả thêm</Label>
          <Textarea id="as-note" maxLength={1000} value={note} onChange={(e) => setNote(e.target.value)} />
        </div>

        <div className="space-y-2">
          <Label htmlFor="as-images">Ảnh minh chứng (tối đa {MAX_IMAGES})</Label>
          <label
            htmlFor="as-images"
            className="flex cursor-pointer items-center gap-2 rounded-xl border border-dashed border-border p-4 text-sm text-muted-foreground hover:bg-muted"
          >
            <ImagePlus className="size-5" />
            {images.length > 0 ? `Đã chọn ${images.length} ảnh` : "Chọn ảnh hàng lỗi / sai"}
          </label>
          <p className="text-xs text-muted-foreground">
            PNG, JPEG, GIF hoặc WebP, tối đa 10 MB mỗi ảnh. Ảnh chỉ bạn và cửa hàng xem được.
          </p>
          <input
            id="as-images"
            type="file"
            accept="image/png,image/jpeg,image/gif,image/webp"
            multiple
            className="sr-only"
            onChange={(e) => setImages(Array.from(e.target.files ?? []).slice(0, MAX_IMAGES))}
          />
        </div>

        {formError ? <Alert tone="danger" title={formError} /> : null}
        <Button size="lg" loading={create.isPending} onClick={submit}>
          Gửi yêu cầu
        </Button>
      </section>
    </div>
  );
}

function Choice({
  selected,
  onClick,
  block,
  children,
}: {
  selected: boolean;
  onClick: () => void;
  block?: boolean;
  children: React.ReactNode;
}) {
  return (
    <button
      type="button"
      role="radio"
      aria-checked={selected}
      onClick={onClick}
      className={cn(
        "rounded-xl border px-4 py-3 text-left text-sm transition-colors",
        block ? "block w-full" : "flex-1",
        selected ? "border-ink bg-ink text-ink-foreground [&_.text-muted-foreground]:text-ink-foreground/70" : "border-border hover:bg-muted",
      )}
    >
      {children}
    </button>
  );
}
