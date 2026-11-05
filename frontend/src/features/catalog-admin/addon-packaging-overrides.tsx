"use client";

import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatNumber } from "@/lib/format";
import {
  useAddOnExclusions,
  useAddOnPackagingOverrideMutations,
  useAddOnPackagingOverrides,
  useAddOns,
} from "./addon-api";
import {
  PACKAGING_EFFECT_LABEL,
  addOnPackagingText,
  overrideBlocker,
  overrideFor,
  packagingAddOnsFor,
  type AddOn,
  type OverrideTarget,
} from "./addon-rules";
import { useProductOptions, useProductVariants } from "./variant-api";
import { variantLabel } from "./variant-rules";

// Quy cách khi khách chọn dịch vụ đóng gói (hộp quà…) cho đúng sản phẩm / phiên bản này: 1 đơn vị ĐẦY ĐỦ (hàng + hộp).
// Không nhập → dùng thông số chung của dịch vụ. Phiên bản có quy cách riêng thắng quy cách chung của sản phẩm.
export function AddOnPackagingOverrides({ productId, categoryId }: { productId: number; categoryId: number }) {
  const own = useAddOns({ productId });
  const shared = useAddOns({ categoryId });
  const { query: exclusions } = useAddOnExclusions(productId);
  const excluded = new Set((exclusions.data ?? []).map((item) => item.addOnId));
  const addOns = packagingAddOnsFor(own.data ?? [], shared.data ?? [], excluded);

  if (own.isPending || shared.isPending || addOns.length === 0) return null;
  return (
    <Card>
      <CardHeader>
        <CardTitle>Quy cách khi có dịch vụ đóng gói</CardTitle>
        <CardDescription>
          Cân nặng và kích thước của 1 đơn vị đã đóng gói khi khách chọn dịch vụ (vd hộp quà). Để trống thì dùng thông số
          chung của dịch vụ.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {addOns.map((addOn) => (
          <AddOnOverrides key={addOn.addOnId} addOn={addOn} productId={productId} />
        ))}
      </CardContent>
    </Card>
  );
}

function AddOnOverrides({ addOn, productId }: { addOn: AddOn; productId: number }) {
  const overrides = useAddOnPackagingOverrides(addOn.addOnId);
  const variants = useProductVariants(productId);
  const options = useProductOptions(productId);
  const list = overrides.data ?? [];

  return (
    <section className="space-y-2">
      <p className="text-sm font-medium">
        {addOn.name}{" "}
        <span className="font-normal text-muted-foreground">
          · {PACKAGING_EFFECT_LABEL[addOn.packagingEffect]} · mặc định {addOnPackagingText(addOn)}
        </span>
      </p>
      {overrides.isError ? <Alert tone="danger" title={errorMessage(overrides.error)} /> : null}
      <OverrideRow
        addOnId={addOn.addOnId}
        label="Chung cho sản phẩm"
        target={{ kind: "product", id: productId }}
        current={overrideFor(list, { kind: "product", id: productId })}
      />
      {(variants.data ?? []).length > 1
        ? variants.data!.map((variant) => {
            const target: OverrideTarget = { kind: "variant", id: variant.productVariantID };
            return (
              <OverrideRow
                key={variant.productVariantID}
                addOnId={addOn.addOnId}
                label={`Riêng: ${variantLabel(variant, options.data ?? [])}`}
                target={target}
                current={overrideFor(list, target)}
              />
            );
          })
        : null}
    </section>
  );
}

const FIELDS = [
  ["weight", "Cân (g)"],
  ["length", "Dài (cm)"],
  ["width", "Rộng (cm)"],
  ["height", "Cao (cm)"],
] as const;
type Values = Record<(typeof FIELDS)[number][0], string>;

function OverrideRow({
  addOnId,
  label,
  target,
  current,
}: {
  addOnId: number;
  label: string;
  target: OverrideTarget;
  current: { weight: number; length: number; width: number; height: number } | undefined;
}) {
  const { save, remove } = useAddOnPackagingOverrideMutations(addOnId);
  const [values, setValues] = useState<Values | null>(null);
  const [error, setError] = useState<string | null>(null);

  const open = () => {
    setValues({
      weight: current ? String(current.weight) : "",
      length: current ? String(current.length) : "",
      width: current ? String(current.width) : "",
      height: current ? String(current.height) : "",
    });
    setError(null);
  };

  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span>{label}</span>
        {current ? (
          <span>
            {formatNumber(current.weight)} g · {formatNumber(current.length)}×{formatNumber(current.width)}×
            {formatNumber(current.height)} cm
          </span>
        ) : (
          <Badge tone="neutral">Dùng thông số của dịch vụ</Badge>
        )}
        {values === null ? (
          <span className="flex gap-1">
            <Button variant="ghost" size="sm" onClick={open}>
              {current ? "Sửa" : "Nhập"}
            </Button>
            {current ? (
              <ConfirmButton
                confirmLabel="Bỏ quy cách riêng"
                loading={remove.isPending}
                onConfirm={async () => {
                  setError(null);
                  try {
                    await remove.mutateAsync(target);
                  } catch (e) {
                    setError(errorMessage(e));
                  }
                }}
              >
                Bỏ
              </ConfirmButton>
            ) : null}
          </span>
        ) : null}
      </div>
      {error ? <Alert tone="danger" title={error} /> : null}
      {values ? (
        <form
          className="space-y-2"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            const blocker = overrideBlocker(values);
            if (blocker) return setError(blocker);
            try {
              await save.mutateAsync({
                target,
                body: {
                  weight: Number(values.weight),
                  length: Number(values.length),
                  width: Number(values.width),
                  height: Number(values.height),
                },
              });
              setValues(null);
              setError(null);
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
            {FIELDS.map(([key, text]) => (
              <div key={key} className="space-y-1">
                <Label className="text-xs">{text}</Label>
                <Input
                  type="number"
                  min={0}
                  aria-label={`${text} — ${label}`}
                  value={values[key]}
                  onChange={(e) => setValues((v) => (v ? { ...v, [key]: e.target.value } : v))}
                />
              </div>
            ))}
          </div>
          <div className="flex gap-2">
            <Button type="submit" size="sm" loading={save.isPending}>
              Lưu
            </Button>
            <Button type="button" variant="ghost" size="sm" onClick={() => setValues(null)}>
              Hủy
            </Button>
          </div>
        </form>
      ) : null}
    </div>
  );
}
