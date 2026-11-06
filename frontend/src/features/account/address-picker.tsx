"use client";

import { Pencil, Plus } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Badge, Skeleton } from "@/components/ui/feedback";
import { cn } from "@/lib/cn";
import { formatAddress, useAddresses, VIETNAM_COUNTRY_ID } from "./address-api";
import { AddressForm } from "./address-form";
import type { UserAddress } from "./types";

// Chọn địa chỉ giao hàng từ sổ địa chỉ, thêm địa chỉ mới (lưu xong được chọn luôn) hoặc sửa một địa chỉ ngay tại chỗ
// (sửa địa chỉ đang chọn → chọn lại để tính lại phí giao). Chưa có địa chỉ nào → mở sẵn form thêm.
export function AddressPicker({
  selectedId,
  onSelect,
  disabled,
}: {
  selectedId: number | null;
  onSelect: (address: UserAddress) => void;
  disabled?: boolean;
}) {
  const addresses = useAddresses();
  const [adding, setAdding] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);

  if (addresses.isPending) return <Skeleton className="h-24" />;
  const list = addresses.data ?? [];
  const showForm = adding || list.length === 0;

  return (
    <div className="space-y-3">
      {list.length > 0 ? (
        <ul className="space-y-2" role="radiogroup" aria-label="Địa chỉ giao hàng">
          {list.map((address) => {
            const selected = address.addressID === selectedId;
            if (address.addressID === editingId)
              return (
                <li key={address.addressID} className="rounded-2xl border border-border bg-card p-5">
                  <p className="mb-4 font-semibold">Sửa địa chỉ giao hàng</p>
                  <AddressForm
                    address={address}
                    onSaved={(saved) => {
                      setEditingId(null);
                      if (saved.addressID === selectedId) onSelect(saved);
                    }}
                    onCancel={() => setEditingId(null)}
                  />
                </li>
              );
            return (
              <li key={address.addressID} className="relative">
                <button
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  disabled={disabled}
                  onClick={() => onSelect(address)}
                  className={cn(
                    "flex w-full items-start gap-3 rounded-2xl border-2 p-4 pr-20 text-left transition-colors",
                    selected ? "border-ink bg-accent/15" : "border-border bg-card hover:border-foreground/40",
                  )}
                >
                  <span
                    className={cn(
                      "mt-1 size-4 shrink-0 rounded-full border-2",
                      selected ? "border-ink bg-ink ring-2 ring-inset ring-card" : "border-foreground/30",
                    )}
                    aria-hidden
                  />
                  <span className="space-y-1">
                    <span className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                      {address.receiverName} · {address.receiverPhone}
                      {address.isDefault ? <Badge tone="accent">Mặc định</Badge> : null}
                    </span>
                    <span className="block text-sm text-muted-foreground">{formatAddress(address)}</span>
                  </span>
                </button>
                {address.countryId === VIETNAM_COUNTRY_ID ? (
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="absolute right-2 top-2"
                    disabled={disabled}
                    onClick={() => {
                      setAdding(false);
                      setEditingId(address.addressID);
                    }}
                    aria-label={`Sửa địa chỉ ${address.receiverName}`}
                  >
                    <Pencil /> Sửa
                  </Button>
                ) : null}
              </li>
            );
          })}
        </ul>
      ) : null}

      {showForm ? (
        <div className="rounded-2xl border border-border bg-card p-5">
          <p className="mb-4 font-semibold">Thêm địa chỉ giao hàng</p>
          <AddressForm
            onSaved={(address) => {
              setAdding(false);
              onSelect(address);
            }}
            onCancel={list.length > 0 ? () => setAdding(false) : undefined}
          />
        </div>
      ) : (
        <Button type="button" variant="outline" size="sm" onClick={() => setAdding(true)} disabled={disabled}>
          <Plus /> Thêm địa chỉ mới
        </Button>
      )}
    </div>
  );
}
