"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { Crosshair, MapPin } from "lucide-react";
import { useState } from "react";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { previewAddress, useCreateAddress, useProvinces, useWards, type AddressPreview } from "./address-api";
import type { UserAddress } from "./types";

const schema = z.object({
  receiverName: z.string().trim().min(1, "Vui lòng nhập tên người nhận.").max(100),
  receiverPhone: z
    .string()
    .trim()
    .regex(/^(\+?84|0)\d{9,10}$/, "Số điện thoại không hợp lệ (vd. 0901234567)."),
  provinceId: z.coerce.number<string>().int().positive("Vui lòng chọn tỉnh/thành."),
  wardId: z.coerce.number<string>().int().positive("Vui lòng chọn phường/xã."),
  addressDetail: z.string().trim().min(5, "Nhập số nhà, tên đường (ít nhất 5 ký tự).").max(255),
  isDefault: z.boolean(),
});
type AddressInput = z.input<typeof schema>;
type AddressValues = z.output<typeof schema>;

type Location = { latitude: number; longitude: number; source: "suggested" | "device" };

// Thêm địa chỉ giao hàng (Việt Nam): nhập → xem vị trí gợi ý trên bản đồ → xác nhận (hoặc dùng vị trí thiết bị) → lưu.
// Backend bắt buộc có previewToken + toạ độ đã xác nhận để đơn vị vận chuyển tính phí đúng.
export function AddressForm({ onSaved, onCancel }: { onSaved: (address: UserAddress) => void; onCancel?: () => void }) {
  const form = useForm<AddressInput, unknown, AddressValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      receiverName: "",
      receiverPhone: "",
      provinceId: "",
      wardId: "",
      addressDetail: "",
      isDefault: true,
    },
  });
  const provinceValue = Number(useWatch({ control: form.control, name: "provinceId" })) || null;
  const provinces = useProvinces();
  const wards = useWards(provinceValue);
  const createAddress = useCreateAddress();
  const [preview, setPreview] = useState<AddressPreview | null>(null);
  const [location, setLocation] = useState<Location | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [locating, setLocating] = useState(false);

  // Đổi bất kỳ ô địa chỉ nào → vị trí cũ không còn đúng, phải xem lại
  const resetLocation = () => {
    setPreview(null);
    setLocation(null);
  };

  const findLocation = form.handleSubmit(async (values) => {
    setFormError(null);
    try {
      const result = await previewAddress({
        provinceId: values.provinceId,
        wardId: values.wardId,
        addressDetail: values.addressDetail,
      });
      setPreview(result);
      setLocation(
        result.latitude !== null && result.longitude !== null
          ? { latitude: result.latitude, longitude: result.longitude, source: "suggested" }
          : null,
      );
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  const locateDevice = () => {
    if (!navigator.geolocation) {
      setFormError("Trình duyệt không hỗ trợ lấy vị trí.");
      return;
    }
    setLocating(true);
    navigator.geolocation.getCurrentPosition(
      (position) => {
        setLocation({ latitude: position.coords.latitude, longitude: position.coords.longitude, source: "device" });
        setLocating(false);
      },
      () => {
        setFormError("Không lấy được vị trí. Hãy cho phép truy cập vị trí hoặc dùng vị trí gợi ý.");
        setLocating(false);
      },
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  const save = form.handleSubmit(async (values) => {
    if (!preview || !location) return;
    setFormError(null);
    try {
      const saved = await createAddress.mutateAsync({
        ...values,
        previewToken: preview.previewToken,
        latitude: location.latitude,
        longitude: location.longitude,
      });
      onSaved(saved);
    } catch (error) {
      // Token xem trước hết hạn (10 phút) / đã dùng → xem lại vị trí
      resetLocation();
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={preview && location ? save : findLocation} className="space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        <div className="grid gap-4 sm:grid-cols-2">
          <FormField<AddressInput> name="receiverName" label="Người nhận" required>
            <Input autoComplete="name" />
          </FormField>
          <FormField<AddressInput> name="receiverPhone" label="Số điện thoại" required>
            <Input type="tel" autoComplete="tel" inputMode="tel" />
          </FormField>
          <FormField<AddressInput> name="provinceId" label="Tỉnh / thành" required>
            <Select
              disabled={provinces.isPending}
              onChangeCapture={() => {
                form.setValue("wardId", "");
                resetLocation();
              }}
            >
              <option value="">{provinces.isPending ? "Đang tải…" : "Chọn tỉnh / thành"}</option>
              {provinces.data?.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </Select>
          </FormField>
          <FormField<AddressInput> name="wardId" label="Phường / xã" required>
            <Select disabled={!provinceValue || wards.isPending} onChangeCapture={resetLocation}>
              <option value="">
                {!provinceValue ? "Chọn tỉnh trước" : wards.isPending ? "Đang tải…" : "Chọn phường / xã"}
              </option>
              {wards.data?.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </Select>
          </FormField>
        </div>
        <FormField<AddressInput> name="addressDetail" label="Số nhà, tên đường" required>
          <Input autoComplete="street-address" onChangeCapture={resetLocation} />
        </FormField>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="size-4 accent-[var(--ink)]" {...form.register("isDefault")} />
          Đặt làm địa chỉ mặc định
        </label>

        {location ? (
          <LocationConfirm location={location} needsConfirmation={preview?.needsConfirmation ?? true} />
        ) : null}
        {preview && !location ? (
          <Alert tone="warning" title="Chưa xác định được vị trí từ địa chỉ này.">
            Hãy dùng vị trí hiện tại của bạn để đơn vị vận chuyển tìm đúng nơi giao.
          </Alert>
        ) : null}

        <div className="flex flex-wrap gap-2">
          {preview ? (
            <Button type="button" variant="outline" onClick={locateDevice} loading={locating}>
              <Crosshair /> Dùng vị trí hiện tại
            </Button>
          ) : null}
          <Button type="submit" loading={form.formState.isSubmitting || createAddress.isPending}>
            {preview && location ? (
              "Xác nhận vị trí và lưu địa chỉ"
            ) : (
              <>
                <MapPin /> Tìm vị trí giao hàng
              </>
            )}
          </Button>
          {onCancel ? (
            <Button type="button" variant="ghost" onClick={onCancel}>
              Hủy
            </Button>
          ) : null}
        </div>
      </form>
    </FormProvider>
  );
}

// Bản đồ nhỏ (OpenStreetMap, không cần khóa API) để khách kiểm tra điểm giao trước khi xác nhận
function LocationConfirm({ location, needsConfirmation }: { location: Location; needsConfirmation: boolean }) {
  const { latitude, longitude } = location;
  const delta = 0.004;
  const bbox = [longitude - delta, latitude - delta, longitude + delta, latitude + delta].join(",");
  return (
    <div className="space-y-2">
      <p className="text-sm">
        {location.source === "device"
          ? "Vị trí hiện tại của bạn:"
          : needsConfirmation
            ? "Vị trí gợi ý từ địa chỉ: kiểm tra điểm đánh dấu có đúng khu vực của bạn không."
            : "Vị trí tìm được từ địa chỉ:"}
      </p>
      <iframe
        title="Vị trí giao hàng trên bản đồ"
        className="h-56 w-full rounded-xl border border-border"
        loading="lazy"
        src={`https://www.openstreetmap.org/export/embed.html?bbox=${bbox}&layer=mapnik&marker=${latitude},${longitude}`}
      />
    </div>
  );
}
