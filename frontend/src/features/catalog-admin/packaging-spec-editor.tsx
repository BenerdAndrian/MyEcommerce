"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { ApiError, errorMessage } from "@/lib/api/errors";
import { sendForm, toFormData } from "@/lib/api/form";
import { formatNumber } from "@/lib/format";
import { useProductOptions, useProductVariants } from "./variant-api";
import { variantLabel } from "./variant-rules";

// Quy cách đóng gói 1 đơn vị (cân gram, kích thước cm): dùng để chia kiện + báo phí ship ở checkout và khi đóng gói.
// Spec của phiên bản (nếu có) thắng spec chung của sản phẩm. Chưa có spec → kho phải nhập kích thước thật khi đóng gói.
type Spec = {
  packagingId: number;
  weight: number;
  width: number;
  length: number;
  height: number;
  description: string | null;
};
type Target = { kind: "product"; id: number } | { kind: "variant"; id: number };

const specKey = (target: Target) => ["packaging-spec", target.kind, target.id] as const;

function useSpec(target: Target) {
  return useQuery({
    queryKey: specKey(target),
    queryFn: async () => {
      try {
        const response =
          target.kind === "product"
            ? await api.GET("/api/packaging-specs/products/{productId}", { params: { path: { productId: target.id } } })
            : await api.GET("/api/packaging-specs/variants/{productVariantId}", {
                params: { path: { productVariantId: target.id } },
              });
        return response.data as unknown as Spec;
      } catch (error) {
        // 404 = chưa có quy cách (không phải lỗi)
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }
    },
  });
}

function useSaveSpec(target: Target) {
  const queryClient = useQueryClient();
  return useMutation({
    // Endpoint nhận multipart [FromForm] (DTO có ô ảnh): gửi JSON thì mọi số thành 0 → 400
    mutationFn: async ({ exists, body }: { exists: boolean; body: Omit<Spec, "packagingId"> }) => {
      const form = toFormData(body);
      if (target.kind === "product")
        await (exists
          ? sendForm("PUT", `/api/packaging-specs/products/${target.id}`, form)
          : sendForm("POST", `/api/packaging-specs/products/${target.id}`, form));
      else
        await (exists
          ? sendForm("PUT", `/api/packaging-specs/variants/${target.id}`, form)
          : sendForm("POST", `/api/packaging-specs/productVariants/${target.id}`, form));
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: specKey(target) }),
  });
}

export function PackagingSpecEditor({ productId }: { productId: number }) {
  const variants = useProductVariants(productId);
  const options = useProductOptions(productId);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Quy cách đóng gói</CardTitle>
        <CardDescription>
          Cân nặng và kích thước của 1 đơn vị đã đóng gói. Phiên bản có quy cách riêng thì dùng của phiên bản.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        <SpecRow label="Chung cho sản phẩm" target={{ kind: "product", id: productId }} />
        {(variants.data ?? []).length > 1
          ? variants.data!.map((variant) => (
              <SpecRow
                key={variant.productVariantID}
                label={`Riêng: ${variantLabel(variant, options.data ?? [])}`}
                target={{ kind: "variant", id: variant.productVariantID }}
                optional
              />
            ))
          : null}
      </CardContent>
    </Card>
  );
}

function SpecRow({ label, target, optional }: { label: string; target: Target; optional?: boolean }) {
  const spec = useSpec(target);
  const save = useSaveSpec(target);
  const [editing, setEditing] = useState(false);
  const [values, setValues] = useState({ weight: "", length: "", width: "", height: "" });
  const [error, setError] = useState<string | null>(null);
  const data = spec.data;

  const open = () => {
    setValues({
      weight: data ? String(data.weight) : "",
      length: data ? String(data.length) : "",
      width: data ? String(data.width) : "",
      height: data ? String(data.height) : "",
    });
    setError(null);
    setEditing(true);
  };

  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium">{label}</span>
        {spec.isPending ? null : data ? (
          <span>
            {formatNumber(data.weight)} g · {formatNumber(data.length)}×{formatNumber(data.width)}×
            {formatNumber(data.height)} cm
          </span>
        ) : (
          <Badge tone={optional ? "neutral" : "warning"}>{optional ? "Dùng quy cách chung" : "Chưa có"}</Badge>
        )}
        {!editing ? (
          <Button variant="ghost" size="sm" onClick={open}>
            {data ? "Sửa" : "Nhập"}
          </Button>
        ) : null}
      </div>
      {spec.isError ? <Alert tone="danger" title={errorMessage(spec.error)} /> : null}
      {editing ? (
        <form
          className="space-y-2"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            const parsed = {
              weight: Number(values.weight),
              length: Number(values.length),
              width: Number(values.width),
              height: Number(values.height),
            };
            if (Object.values(parsed).some((value) => !(value > 0))) return setError("Mọi giá trị phải lớn hơn 0.");
            try {
              await save.mutateAsync({
                exists: data != null,
                body: { ...parsed, description: data?.description ?? null },
              });
              setEditing(false);
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          <div className="grid grid-cols-4 gap-2">
            {(
              [
                ["weight", "Cân (g)"],
                ["length", "Dài (cm)"],
                ["width", "Rộng (cm)"],
                ["height", "Cao (cm)"],
              ] as const
            ).map(([key, text]) => (
              <div key={key} className="space-y-1">
                <Label className="text-xs">{text}</Label>
                <Input
                  type="number"
                  min={0}
                  value={values[key]}
                  onChange={(e) => setValues((current) => ({ ...current, [key]: e.target.value }))}
                />
              </div>
            ))}
          </div>
          <div className="flex gap-2">
            <Button type="submit" size="sm" loading={save.isPending}>
              Lưu
            </Button>
            <Button type="button" variant="ghost" size="sm" onClick={() => setEditing(false)}>
              Hủy
            </Button>
          </div>
        </form>
      ) : null}
    </div>
  );
}
