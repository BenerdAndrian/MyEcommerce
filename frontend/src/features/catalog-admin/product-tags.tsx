"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus, X } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge } from "@/components/ui/feedback";
import { Select } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { useAdminTags, type AdminTag } from "./taxonomy-api";

// Gắn / gỡ tag cho một sản phẩm (Admin). Tag đang tắt vẫn gắn được nhưng khách không thấy.
export function ProductTags({ productId }: { productId: number }) {
  const queryClient = useQueryClient();
  const key = ["admin-product-tags", productId] as const;
  const current = useQuery({
    queryKey: key,
    queryFn: async () =>
      ((await api.GET("/api/products/{productId}/tags", { params: { path: { productId } } })).data ??
        []) as unknown as AdminTag[],
  });
  const all = useAdminTags();
  const [adding, setAdding] = useState("");
  const change = useMutation({
    mutationFn: async ({ tagId, attach }: { tagId: number; attach: boolean }) => {
      const params = { params: { path: { productId, tagId } } };
      if (attach) await api.POST("/api/products/{productId}/tags/{tagId}", params);
      else await api.DELETE("/api/products/{productId}/tags/{tagId}", params);
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: key }),
  });

  const held = new Set((current.data ?? []).map((tag) => tag.tagId));
  const options = (all.data ?? []).filter((tag) => !held.has(tag.tagId));

  return (
    <Card>
      <CardHeader>
        <CardTitle>Tag</CardTitle>
        <CardDescription>Nhãn hiển thị và dùng cho khuyến mãi theo tag.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {current.isError ? <Alert tone="danger" title={errorMessage(current.error)} /> : null}
        {change.isError ? <Alert tone="danger" title={errorMessage(change.error)} /> : null}
        <ul className="flex flex-wrap gap-2">
          {(current.data ?? []).map((tag) => (
            <li key={tag.tagId}>
              <Badge tone={tag.isActive ? "neutral" : "warning"} className="gap-1.5 py-1 pr-1.5">
                {tag.title || tag.tagCode}
                {tag.isActive ? null : " (tắt)"}
                <button
                  type="button"
                  disabled={change.isPending}
                  aria-label={`Gỡ tag ${tag.title || tag.tagCode}`}
                  className="rounded-full p-0.5 hover:bg-foreground/10 disabled:opacity-50"
                  onClick={() => change.mutate({ tagId: tag.tagId, attach: false })}
                >
                  <X className="size-3" />
                </button>
              </Badge>
            </li>
          ))}
          {current.data?.length === 0 ? <li className="text-sm text-muted-foreground">Chưa gắn tag.</li> : null}
        </ul>
        {options.length > 0 ? (
          <form
            className="flex gap-2"
            onSubmit={async (event) => {
              event.preventDefault();
              if (!adding) return;
              await change.mutateAsync({ tagId: Number(adding), attach: true }).catch(() => {});
              setAdding("");
            }}
          >
            <Select aria-label="Tag thêm" value={adding} onChange={(event) => setAdding(event.target.value)}>
              <option value="">— Chọn tag —</option>
              {options.map((tag) => (
                <option key={tag.tagId} value={tag.tagId}>
                  {tag.title || tag.tagCode}
                </option>
              ))}
            </Select>
            <Button type="submit" variant="outline" disabled={!adding || change.isPending}>
              <Plus /> Gắn
            </Button>
          </form>
        ) : null}
      </CardContent>
    </Card>
  );
}
