"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Star, Upload } from "lucide-react";
import { useRef, useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Select } from "@/components/ui/input";
import { ProductImage } from "@/features/catalog/product-image";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { postForm } from "@/lib/api/form";
import { PRODUCTS_KEY } from "./product-admin-api";
import { useProductOptions, useProductVariants } from "./variant-api";
import { variantLabel } from "./variant-rules";

type AdminImage = {
  productImageId: number;
  productVariantId: number | null;
  url: string;
  isPrimary: boolean;
  displayOrder: number;
};

type UploadResult = { uploaded: unknown[]; failed: { fileName: string; message: string }[] };

// Định dạng backend nhận (CloudStorageService): SVG / PDF bị chặn
const ACCEPTED = "image/jpeg,image/png,image/webp,image/gif";

// Tên trường multipart theo [FromForm] List<UploadProductImageDto> productImageDto của backend
export function imageUploadForm(files: File[], variantId: number | null, firstIsPrimary: boolean): FormData {
  const form = new FormData();
  files.forEach((file, index) => {
    form.append(`productImageDto[${index}].Image`, file);
    form.append(`productImageDto[${index}].IsPrimary`, String(firstIsPrimary && index === 0));
    if (variantId !== null) form.append(`productImageDto[${index}].ProductVariantId`, String(variantId));
  });
  return form;
}

// Ảnh sản phẩm (Admin): ảnh chung hoặc ảnh riêng của một phiên bản, đặt ảnh chính, xóa.
// Xóa ảnh: backend gỡ khỏi sản phẩm ngay và xóa file trên cloud qua outbox (an toàn khi cloud lỗi).
export function ProductImageManager({ productId }: { productId: number }) {
  const queryClient = useQueryClient();
  const key = ["admin-product-images", productId] as const;
  const images = useQuery({
    queryKey: key,
    queryFn: async () =>
      ((await api.GET("/api/ProductImage/{productID}", { params: { path: { productID: productId } } })).data ??
        []) as unknown as AdminImage[],
  });
  const options = useProductOptions(productId);
  const variants = useProductVariants(productId);
  const inputRef = useRef<HTMLInputElement>(null);
  const [target, setTarget] = useState("");
  const [message, setMessage] = useState<{ tone: "success" | "danger" | "warning"; text: string } | null>(null);

  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: key }),
      queryClient.invalidateQueries({ queryKey: PRODUCTS_KEY }),
    ]);

  const upload = useMutation({
    mutationFn: (files: File[]) => {
      const variantId = target ? Number(target) : null;
      const list = images.data ?? [];
      // Nhóm chưa có ảnh nào → ảnh đầu tiên tải lên làm ảnh chính
      const groupEmpty = !list.some((image) => image.productVariantId === variantId);
      return postForm<UploadResult>(`/api/ProductImage/${productId}`, imageUploadForm(files, variantId, groupEmpty));
    },
    onSuccess: async (result) => {
      await refresh();
      setMessage(
        result.failed.length > 0
          ? {
              tone: "warning",
              text: `Tải lên ${result.uploaded.length} ảnh; lỗi: ${result.failed.map((item) => `${item.fileName} (${item.message})`).join(", ")}`,
            }
          : { tone: "success", text: `Đã tải lên ${result.uploaded.length} ảnh.` },
      );
    },
    onError: (error) => setMessage({ tone: "danger", text: errorMessage(error) }),
  });

  const change = useMutation({
    mutationFn: async (input: { kind: "primary" | "delete"; imageId: number }) => {
      if (input.kind === "primary")
        await api.PATCH("/api/ProductImage/{productID}/{productImageID}/primary", {
          params: { path: { productID: productId, productImageID: input.imageId } },
        });
      else await api.DELETE("/api/ProductImage/{productImageID}", { params: { path: { productImageID: input.imageId } } });
    },
    onSuccess: async () => {
      await refresh();
      setMessage(null);
    },
    onError: (error) => setMessage({ tone: "danger", text: errorMessage(error) }),
  });

  if (images.isPending) return <Skeleton className="h-48" />;
  if (images.isError) return <Alert tone="danger" title={errorMessage(images.error)} />;

  const optionList = options.data ?? [];
  const variantName = (id: number | null) => {
    if (id === null) return "Ảnh chung";
    const variant = variants.data?.find((item) => item.productVariantID === id);
    return variant ? variantLabel(variant, optionList) : `Phiên bản #${id}`;
  };
  const sorted = images.data.toSorted(
    (a, b) =>
      (a.productVariantId ?? 0) - (b.productVariantId ?? 0) ||
      Number(b.isPrimary) - Number(a.isPrimary) ||
      a.displayOrder - b.displayOrder,
  );

  return (
    <Card>
      <CardHeader>
        <CardTitle>Ảnh ({images.data.length})</CardTitle>
        <CardDescription>
          JPEG, PNG, WebP hoặc GIF. Ảnh riêng của phiên bản hiện khi khách chọn phiên bản đó; không có thì dùng ảnh chung.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {message ? <Alert tone={message.tone} title={message.text} /> : null}
        <div className="flex flex-wrap items-center gap-2">
          <Select aria-label="Ảnh cho" className="w-56" value={target} onChange={(event) => setTarget(event.target.value)}>
            <option value="">Ảnh chung của sản phẩm</option>
            {(variants.data ?? []).map((variant) => (
              <option key={variant.productVariantID} value={variant.productVariantID}>
                Riêng: {variantLabel(variant, optionList)}
              </option>
            ))}
          </Select>
          <input
            ref={inputRef}
            type="file"
            accept={ACCEPTED}
            multiple
            hidden
            onChange={(event) => {
              const files = [...(event.target.files ?? [])];
              event.target.value = "";
              if (files.length > 0) upload.mutate(files);
            }}
          />
          <Button variant="outline" loading={upload.isPending} onClick={() => inputRef.current?.click()}>
            <Upload /> Tải ảnh lên
          </Button>
        </div>

        {sorted.length === 0 ? (
          <p className="text-sm text-muted-foreground">Chưa có ảnh.</p>
        ) : (
          <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4">
            {sorted.map((image) => (
              <li key={image.productImageId} className="space-y-2 rounded-xl border border-border p-2">
                <ProductImage src={image.url} alt={variantName(image.productVariantId)} sizes="200px" className="aspect-square rounded-lg" />
                <div className="flex flex-wrap items-center gap-1">
                  <Badge>{variantName(image.productVariantId)}</Badge>
                  {image.isPrimary ? <Badge tone="accent">Ảnh chính</Badge> : null}
                </div>
                <div className="flex flex-wrap gap-1">
                  {image.isPrimary ? null : (
                    <Button
                      variant="ghost"
                      size="sm"
                      disabled={change.isPending}
                      onClick={() => change.mutate({ kind: "primary", imageId: image.productImageId })}
                    >
                      <Star /> Đặt chính
                    </Button>
                  )}
                  <ConfirmButton
                    disabled={change.isPending}
                    onConfirm={() => change.mutateAsync({ kind: "delete", imageId: image.productImageId }).catch(() => {})}
                  >
                    Xóa
                  </ConfirmButton>
                </div>
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  );
}
