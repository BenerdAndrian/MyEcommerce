"use client";

import { MapPin, Pencil, Plus, X } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { MapPreview } from "@/components/common/map-preview";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Select } from "@/components/ui/input";
import { useProvinces, useWards, type AddressPreview } from "@/features/account/address-api";
import { errorMessage } from "@/lib/api/errors";
import {
  previewWarehouseAddress,
  useAdminWarehouses,
  useStaffAssignment,
  useWarehouseMutations,
  useWarehouseStaff,
  type AdminWarehouse,
} from "./warehouse-api";
import { useWarehouseMethods, useWarehouseProviders } from "@/features/shipping-config/shipping-config-api";
import { WAREHOUSE_PHONE, deliveryReadiness, needsLocation, parseCoordinate } from "./warehouse-rules";

// Kho (Admin): danh sách + form thêm / sửa (địa chỉ Việt Nam, tìm toạ độ, xác nhận trên bản đồ) + nhân viên được phân công
export function WarehouseManager() {
  const warehouses = useAdminWarehouses();
  const staff = useWarehouseStaff();
  const { remove } = useWarehouseMutations();
  const [editing, setEditing] = useState<AdminWarehouse | null | undefined>(undefined);
  const [error, setError] = useState<string | null>(null);

  if (warehouses.isPending) return <Skeleton className="h-64" />;
  if (warehouses.isError) return <Alert tone="danger" title={errorMessage(warehouses.error)} />;

  return (
    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[1fr_440px]">
      <div className="space-y-4">
        <div className="flex justify-end">
          <Button onClick={() => setEditing(null)}>
            <Plus /> Thêm kho
          </Button>
        </div>
        {error ? <Alert tone="danger" title={error} /> : null}
        <ul className="space-y-3">
          {warehouses.data.map((warehouse) => (
            <li key={warehouse.warehouseID}>
              <Card>
                <CardContent className="space-y-3 pt-5">
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div>
                      <p className="font-medium">{warehouse.warehouseName}</p>
                      <p className="text-sm text-muted-foreground">
                        {[warehouse.addressDetail, warehouse.wardName, warehouse.provinceName]
                          .filter(Boolean)
                          .join(", ")}
                      </p>
                      <p className="text-xs text-muted-foreground">{warehouse.contactPhone ?? "Chưa có SĐT liên hệ"}</p>
                    </div>
                    <div className="flex flex-wrap gap-1">
                      <Badge tone={warehouse.isActive ? "success" : "neutral"}>
                        {warehouse.isActive ? "Đang hoạt động" : "Ngừng hoạt động"}
                      </Badge>
                      {warehouse.acceptsOnlineOrders ? <Badge tone="info">Nhận đơn online</Badge> : null}
                      {warehouse.latitude === null ? <Badge tone="warning">Thiếu toạ độ</Badge> : null}
                    </div>
                  </div>
                  {warehouse.acceptsOnlineOrders && warehouse.isActive ? (
                    <DeliveryStatus warehouseId={warehouse.warehouseID} />
                  ) : null}
                  <StaffList warehouseId={warehouse.warehouseID} staff={staff.data ?? []} />
                  <div className="flex gap-2">
                    <Button variant="outline" size="sm" onClick={() => setEditing(warehouse)}>
                      <Pencil /> Sửa
                    </Button>
                    <ConfirmButton
                      onConfirm={async () => {
                        setError(null);
                        await remove.mutateAsync(warehouse.warehouseID).catch((e) => setError(errorMessage(e)));
                      }}
                    >
                      Xóa
                    </ConfirmButton>
                  </div>
                </CardContent>
              </Card>
            </li>
          ))}
        </ul>
      </div>
      {editing !== undefined ? (
        <WarehouseForm key={editing?.warehouseID ?? "new"} warehouse={editing} onDone={() => setEditing(undefined)} />
      ) : null}
    </div>
  );
}

// "Nhận đơn online" chỉ là công tắc của kho: giao tận nơi còn cần phương thức giao + hãng vận chuyển bật ở trang
// Cấu hình giao hàng. Thiếu → đơn online của hàng trong kho này chỉ nhận tại cửa hàng (nếu kho thuộc cửa hàng).
function DeliveryStatus({ warehouseId }: { warehouseId: number }) {
  const methods = useWarehouseMethods(warehouseId);
  const providers = useWarehouseProviders(warehouseId);
  if (!methods.data || !providers.data) return null;
  const readiness = deliveryReadiness(methods.data, providers.data);
  if (readiness === "ready") return <Badge tone="success">Giao tận nơi được</Badge>;
  return (
    <Alert
      tone="warning"
      title={
        readiness === "noMethod"
          ? "Chưa bật phương thức giao: đơn online chỉ nhận tại cửa hàng"
          : "Chưa bật hãng vận chuyển: chưa báo giá giao tận nơi được"
      }
    >
      <Link href="/admin/shipping" className="font-semibold text-foreground underline underline-offset-4">
        Mở cấu hình giao hàng
      </Link>
    </Alert>
  );
}

function StaffList({
  warehouseId,
  staff,
}: {
  warehouseId: number;
  staff: { userId: number; userName: string; warehouseId: number }[];
}) {
  const assignment = useStaffAssignment();
  const [userId, setUserId] = useState("");
  const mine = staff.filter((item) => item.warehouseId === warehouseId);
  return (
    <div className="space-y-2">
      <p className="text-sm font-medium">Nhân viên kho</p>
      {assignment.isError ? <Alert tone="danger" title={errorMessage(assignment.error)} /> : null}
      <ul className="flex flex-wrap gap-2">
        {mine.map((item) => (
          <li key={item.userId}>
            <Badge className="gap-1.5 py-1 pr-1.5">
              {item.userName}
              <button
                type="button"
                aria-label={`Bỏ phân công ${item.userName}`}
                className="rounded-full p-0.5 hover:bg-foreground/10"
                onClick={() => assignment.mutate({ userId: item.userId, warehouseId, assign: false })}
              >
                <X className="size-3" />
              </button>
            </Badge>
          </li>
        ))}
        {mine.length === 0 ? <li className="text-sm text-muted-foreground">Chưa phân công ai.</li> : null}
      </ul>
      <form
        className="flex gap-2"
        onSubmit={async (event) => {
          event.preventDefault();
          if (!(Number(userId) > 0)) return;
          await assignment
            .mutateAsync({ userId: Number(userId), warehouseId, assign: true })
            .then(() => setUserId(""))
            .catch(() => {});
        }}
      >
        <Input
          aria-label="Mã tài khoản nhân viên"
          className="w-48"
          type="number"
          min={1}
          placeholder="Mã tài khoản (#)"
          value={userId}
          onChange={(event) => setUserId(event.target.value)}
        />
        <Button type="submit" variant="outline" size="sm" disabled={assignment.isPending || !(Number(userId) > 0)}>
          <Plus /> Phân công
        </Button>
      </form>
      <p className="text-xs text-muted-foreground">Tài khoản cần vai trò Warehouse (thêm ở màn Người dùng).</p>
    </div>
  );
}

function WarehouseForm({ warehouse, onDone }: { warehouse: AdminWarehouse | null; onDone: () => void }) {
  const { save } = useWarehouseMutations();
  const provinces = useProvinces();
  const [name, setName] = useState(warehouse?.warehouseName ?? "");
  const [phone, setPhone] = useState(warehouse?.contactPhone ?? "");
  const [provinceId, setProvinceId] = useState<number | null>(warehouse?.provinceId ?? null);
  const [wardId, setWardId] = useState<number | null>(warehouse?.wardId ?? null);
  const [detail, setDetail] = useState(warehouse?.addressDetail ?? "");
  const [isActive, setIsActive] = useState(warehouse?.isActive ?? true);
  const [online, setOnline] = useState(warehouse?.acceptsOnlineOrders ?? true);
  const [preview, setPreview] = useState<AddressPreview | null>(null);
  const [lat, setLat] = useState("");
  const [lng, setLng] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [locating, setLocating] = useState(false);
  const wards = useWards(provinceId);

  const address = { provinceId, wardId, addressDetail: detail };
  const mustLocate = needsLocation(warehouse, address);
  const latitude = parseCoordinate(lat, "lat");
  const longitude = parseCoordinate(lng, "lng");
  const located = !mustLocate || (preview !== null && latitude !== null && longitude !== null);

  // Đổi địa chỉ → vị trí cũ không còn đúng
  const resetLocation = () => {
    setPreview(null);
    setLat("");
    setLng("");
  };

  const findLocation = async () => {
    setError(null);
    if (!provinceId || !wardId || detail.trim().length < 5)
      return setError("Chọn tỉnh / phường và nhập số nhà, tên đường (ít nhất 5 ký tự).");
    setLocating(true);
    try {
      const result = await previewWarehouseAddress({ provinceId, wardId, addressDetail: detail.trim() });
      setPreview(result);
      setLat(result.latitude?.toString() ?? "");
      setLng(result.longitude?.toString() ?? "");
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setLocating(false);
    }
  };

  return (
    <Card className="xl:sticky xl:top-6">
      <CardHeader>
        <CardTitle>{warehouse ? `Sửa ${warehouse.warehouseName}` : "Thêm kho"}</CardTitle>
        <CardDescription>
          Kho phải có toạ độ để tính phí và tuyến giao (giao siêu tốc theo khoảng cách).
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form
          className="space-y-4"
          noValidate
          onSubmit={async (event) => {
            event.preventDefault();
            setError(null);
            if (!name.trim()) return setError("Nhập tên kho.");
            if (phone.trim() && !WAREHOUSE_PHONE.test(phone.trim())) return setError("Số điện thoại không hợp lệ.");
            if (!provinceId || !wardId) return setError("Chọn tỉnh / thành và phường / xã.");
            if (!located) return setError("Bấm “Tìm vị trí” và kiểm tra toạ độ trước khi lưu.");
            try {
              await save.mutateAsync({
                id: warehouse?.warehouseID ?? null,
                input: {
                  warehouseName: name.trim(),
                  addressDetail: detail.trim(),
                  contactPhone: phone.trim() || null,
                  provinceId,
                  wardId,
                  isActive,
                  acceptsOnlineOrders: online,
                  previewToken: mustLocate ? preview!.previewToken : null,
                  latitude: mustLocate ? latitude : null,
                  longitude: mustLocate ? longitude : null,
                },
              });
              onDone();
            } catch (e) {
              setError(errorMessage(e));
            }
          }}
        >
          {error ? <Alert tone="danger" title={error} /> : null}
          <div className="space-y-1.5">
            <Label htmlFor="wh-name">Tên kho</Label>
            <Input id="wh-name" maxLength={150} value={name} onChange={(e) => setName(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="wh-phone">SĐT liên hệ (hãng vận chuyển cần khi hoàn hàng)</Label>
            <Input
              id="wh-phone"
              inputMode="tel"
              maxLength={20}
              value={phone}
              onChange={(e) => setPhone(e.target.value)}
            />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1.5">
              <Label htmlFor="wh-province">Tỉnh / thành</Label>
              <Select
                id="wh-province"
                value={provinceId ?? ""}
                onChange={(e) => {
                  setProvinceId(Number(e.target.value) || null);
                  setWardId(null);
                  resetLocation();
                }}
              >
                <option value="">— Chọn —</option>
                {(provinces.data ?? []).map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.name}
                  </option>
                ))}
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="wh-ward">Phường / xã</Label>
              <Select
                id="wh-ward"
                value={wardId ?? ""}
                disabled={!provinceId}
                onChange={(e) => {
                  setWardId(Number(e.target.value) || null);
                  resetLocation();
                }}
              >
                <option value="">— Chọn —</option>
                {(wards.data ?? []).map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.name}
                  </option>
                ))}
              </Select>
            </div>
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="wh-detail">Số nhà, tên đường</Label>
            <Input
              id="wh-detail"
              maxLength={255}
              value={detail}
              onChange={(e) => {
                setDetail(e.target.value);
                resetLocation();
              }}
            />
          </div>

          {mustLocate ? (
            <div className="space-y-3 rounded-xl bg-muted/50 p-3">
              <Button type="button" variant="outline" loading={locating} onClick={findLocation}>
                <MapPin /> Tìm vị trí
              </Button>
              {preview ? (
                <>
                  <p className="text-sm">
                    {preview.needsConfirmation
                      ? "Vị trí gợi ý chưa chắc chắn: kiểm tra bản đồ, sửa toạ độ nếu cần."
                      : "Đã tìm được vị trí từ địa chỉ."}
                  </p>
                  <div className="grid grid-cols-2 gap-3">
                    <div className="space-y-1.5">
                      <Label htmlFor="wh-lat">Vĩ độ</Label>
                      <Input id="wh-lat" value={lat} onChange={(e) => setLat(e.target.value)} />
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor="wh-lng">Kinh độ</Label>
                      <Input id="wh-lng" value={lng} onChange={(e) => setLng(e.target.value)} />
                    </div>
                  </div>
                  {latitude !== null && longitude !== null ? (
                    <MapPreview latitude={latitude} longitude={longitude} title="Vị trí kho trên bản đồ" />
                  ) : (
                    <p className="text-xs text-danger">Nhập vĩ độ / kinh độ hợp lệ.</p>
                  )}
                </>
              ) : null}
            </div>
          ) : null}

          <div className="space-y-2 text-sm">
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} /> Đang hoạt
              động
            </label>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={online} onChange={(e) => setOnline(e.target.checked)} /> Nhận phân bổ đơn
              online
            </label>
          </div>
          <div className="flex gap-2">
            <Button type="submit" loading={save.isPending}>
              Lưu
            </Button>
            <Button type="button" variant="ghost" onClick={onDone}>
              Hủy
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  );
}
