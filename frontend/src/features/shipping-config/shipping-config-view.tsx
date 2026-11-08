"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Select } from "@/components/ui/input";
import { useAdminWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import {
  useSaveLimits,
  useShippingLimits,
  useWarehouseMethods,
  useWarehouseProviders,
  useWarehouseShippingAction,
  type OversizedLimits,
  type ParcelLimits,
  type WarehouseProvider,
} from "./shipping-config-api";

const PARCEL_FIELDS: [keyof ParcelLimits, string][] = [
  ["maxParcelWeight", "Cân tối đa (g)"],
  ["maxParcelLength", "Dài tối đa (cm)"],
  ["maxParcelWidth", "Rộng tối đa (cm)"],
  ["maxParcelHeight", "Cao tối đa (cm)"],
  ["maxParcelDimensionSum", "Tổng D+R+C tối đa (cm)"],
];

const OVERSIZED_FIELDS: [keyof OversizedLimits, string][] = [
  ["oversizedMaxWeight", "Cân tối đa (g)"],
  ["oversizedMaxLength", "Dài tối đa (cm)"],
  ["oversizedMaxWidth", "Rộng tối đa (cm)"],
  ["oversizedMaxHeight", "Cao tối đa (cm)"],
  ["oversizedMaxDimensionSum", "Tổng D+R+C tối đa (cm)"],
];

// Cấu hình giao hàng (Admin): giới hạn kiện (dùng khi chia kiện ở checkout và đóng gói), phương thức + hãng theo kho
export function ShippingConfigView() {
  const limits = useShippingLimits();
  const warehouses = useAdminWarehouses();
  const [warehouseId, setWarehouseId] = useState<number | null>(null);
  const selected = warehouseId ?? warehouses.data?.[0]?.warehouseID ?? null;

  return (
    <div className="space-y-6">
      {limits.isError ? <Alert tone="danger" title={errorMessage(limits.error)} /> : null}
      {limits.data ? (
        <div className="grid gap-6 lg:grid-cols-2">
          <LimitsCard
            title="Kiện thường"
            description="Vượt một giới hạn → tách kiện hoặc thành kiện cồng kềnh."
            fields={PARCEL_FIELDS}
            values={limits.data.parcelLimits}
            updatedAt={limits.data.parcelLimitsUpdatedAt}
            kind="parcel"
          />
          <LimitsCard
            title="Kiện cồng kềnh"
            description="Giới hạn cho kiện quá khổ (vượt nữa thì không giao được)."
            fields={OVERSIZED_FIELDS}
            values={limits.data.oversizedLimits}
            updatedAt={limits.data.oversizedLimitsUpdatedAt}
            kind="oversized"
          />
        </div>
      ) : (
        <Skeleton className="h-48" />
      )}

      <div className="flex items-center gap-3">
        <Label htmlFor="cfg-warehouse">Kho</Label>
        <Select
          id="cfg-warehouse"
          className="w-60"
          value={selected ?? ""}
          onChange={(event) => setWarehouseId(Number(event.target.value))}
        >
          {(warehouses.data ?? []).map((warehouse) => (
            <option key={warehouse.warehouseID} value={warehouse.warehouseID}>
              {warehouse.warehouseName}
            </option>
          ))}
        </Select>
      </div>
      {selected !== null ? (
        <div className="grid gap-6 lg:grid-cols-2" key={selected}>
          <MethodsCard warehouseId={selected} />
          <ProvidersCard warehouseId={selected} />
        </div>
      ) : null}
    </div>
  );
}

function LimitsCard<T extends ParcelLimits | OversizedLimits>({
  title,
  description,
  fields,
  values,
  updatedAt,
  kind,
}: {
  title: string;
  description: string;
  fields: [keyof T, string][];
  values: T | null;
  updatedAt: string | null;
  kind: "parcel" | "oversized";
}) {
  const save = useSaveLimits();
  const [draft, setDraft] = useState<Record<string, string>>(() =>
    Object.fromEntries(fields.map(([key]) => [key, values ? String(values[key]) : ""])),
  );
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  return (
    <Card>
      <CardHeader>
        <CardTitle>{title}</CardTitle>
        <CardDescription>
          {description} {updatedAt ? `Cập nhật ${formatDateTime(updatedAt)}.` : "Chưa cấu hình."}
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-3"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            setError(null);
            setSaved(false);
            const parsed = Object.fromEntries(fields.map(([key]) => [key, Number(draft[key as string])]));
            if (Object.values(parsed).some((value) => !(value > 0))) return setError("Mọi giới hạn phải lớn hơn 0.");
            try {
              if (kind === "parcel") await save.mutateAsync({ kind, values: parsed as ParcelLimits });
              else await save.mutateAsync({ kind, values: parsed as OversizedLimits });
              setSaved(true);
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          {saved ? <Alert tone="success" title="Đã lưu (áp cho đơn mới)." /> : null}
          <div className="grid grid-cols-2 gap-3">
            {fields.map(([key, label]) => (
              <div key={key as string} className="space-y-1.5">
                <Label htmlFor={`${kind}-${key as string}`}>{label}</Label>
                <Input
                  id={`${kind}-${key as string}`}
                  type="number"
                  min={0}
                  value={draft[key as string]}
                  onChange={(e) => setDraft((current) => ({ ...current, [key as string]: e.target.value }))}
                />
              </div>
            ))}
          </div>
          <Button type="submit" loading={save.isPending}>
            Lưu
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}

function MethodsCard({ warehouseId }: { warehouseId: number }) {
  const methods = useWarehouseMethods(warehouseId);
  const action = useWarehouseShippingAction(warehouseId);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Phương thức giao</CardTitle>
        <CardDescription>Khách chỉ thấy phương thức đang bật của kho được phân bổ.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-2">
        {methods.isError ? <Alert tone="danger" title={errorMessage(methods.error)} /> : null}
        {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
        {(methods.data ?? []).map((method) => (
          <label
            key={method.shippingMethodId}
            className="flex items-center justify-between gap-3 rounded-xl border border-border p-3 text-sm"
          >
            <span className="font-medium">{method.shippingMethodName}</span>
            <input
              type="checkbox"
              aria-label={method.shippingMethodName}
              checked={method.isActive}
              disabled={action.isPending}
              onChange={(event) =>
                action.mutate({
                  kind: "method",
                  shippingMethodId: method.shippingMethodId,
                  isActive: event.target.checked,
                })
              }
            />
          </label>
        ))}
        {methods.data?.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có phương thức.</p> : null}
      </CardContent>
    </Card>
  );
}

function ProvidersCard({ warehouseId }: { warehouseId: number }) {
  const providers = useWarehouseProviders(warehouseId);
  const action = useWarehouseShippingAction(warehouseId);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Hãng vận chuyển</CardTitle>
        <CardDescription>
          Bật được khi hãng đang hoạt động, đã tích hợp và có thông tin kết nối (cấu hình máy chủ, không nhập ở đây).
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {providers.isError ? <Alert tone="danger" title={errorMessage(providers.error)} /> : null}
        {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
        {(providers.data ?? []).map((provider) => (
          <ProviderRow
            key={provider.providerCode}
            provider={provider}
            pending={action.isPending}
            onSave={(isEnabled, externalShopId) =>
              action.mutateAsync({ kind: "provider", providerCode: provider.providerCode, isEnabled, externalShopId })
            }
          />
        ))}
      </CardContent>
    </Card>
  );
}

function ProviderRow({
  provider,
  pending,
  onSave,
}: {
  provider: WarehouseProvider;
  pending: boolean;
  onSave: (isEnabled: boolean, externalShopId: string | null) => Promise<unknown>;
}) {
  const [shopId, setShopId] = useState(provider.externalShopId ?? "");
  const usable = provider.isProviderActive && provider.hasAdapter && provider.isConfigured;
  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium">
          {provider.providerName}{" "}
          <span className="font-mono text-xs text-muted-foreground">{provider.providerCode}</span>
        </span>
        <div className="flex flex-wrap gap-1">
          {!provider.isProviderActive ? <Badge>Hãng đang tắt</Badge> : null}
          {!provider.hasAdapter ? <Badge tone="warning">Chưa tích hợp</Badge> : null}
          {provider.hasAdapter && !provider.isConfigured ? <Badge tone="warning">Chưa có kết nối</Badge> : null}
          <Badge tone={provider.isEnabled ? "success" : "neutral"}>
            {provider.isEnabled ? "Đang dùng" : "Không dùng"}
          </Badge>
        </div>
      </div>
      <div className="flex flex-wrap items-end gap-2">
        <div className="space-y-1">
          <Label htmlFor={`shop-${provider.providerCode}`} className="text-xs">
            Mã shop / điểm lấy hàng ở hãng (bỏ trống = mặc định)
          </Label>
          <Input
            id={`shop-${provider.providerCode}`}
            className="w-48"
            value={shopId}
            disabled={!usable}
            onChange={(e) => setShopId(e.target.value)}
          />
        </div>
        <Button
          variant={provider.isEnabled ? "outline" : "primary"}
          size="sm"
          disabled={pending || (!usable && !provider.isEnabled)}
          onClick={() => onSave(!provider.isEnabled, shopId.trim() || null).catch(() => {})}
        >
          {provider.isEnabled ? "Tắt" : "Bật"}
        </Button>
        {provider.isEnabled ? (
          <Button
            variant="ghost"
            size="sm"
            disabled={pending}
            onClick={() => onSave(true, shopId.trim() || null).catch(() => {})}
          >
            Lưu mã shop
          </Button>
        ) : null}
      </div>
    </div>
  );
}
