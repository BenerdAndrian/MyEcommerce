"use client";

import { Pencil, Plus, Star, Trash2 } from "lucide-react";
import { useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { formatAddress, useAddresses, useDeleteAddress, useSetDefaultAddress, VIETNAM_COUNTRY_ID } from "./address-api";
import { AddressForm } from "./address-form";

// Sổ địa chỉ: xem, đặt mặc định, sửa, xóa (hỏi xác nhận), thêm mới
export function AddressBook() {
  const addresses = useAddresses();
  const setDefault = useSetDefaultAddress();
  const remove = useDeleteAddress();
  const [adding, setAdding] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const error = setDefault.error ?? remove.error;

  if (addresses.isPending) return <Skeleton className="h-48" />;
  if (addresses.isError) return <Alert tone="danger" title={errorMessage(addresses.error)} />;
  const list = addresses.data;

  return (
    <div className="space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="space-y-2">
          <p className="eyebrow">Tài khoản</p>
          <h1 className="display text-4xl">Sổ địa chỉ</h1>
        </div>
        {!adding ? (
          <Button onClick={() => setAdding(true)}>
            <Plus /> Thêm địa chỉ
          </Button>
        ) : null}
      </header>

      {error ? <Alert tone="danger" title={errorMessage(error)} /> : null}

      {adding ? (
        <div className="rounded-2xl border border-border bg-card p-5">
          <p className="mb-4 font-semibold">Địa chỉ mới</p>
          <AddressForm onSaved={() => setAdding(false)} onCancel={() => setAdding(false)} />
        </div>
      ) : null}

      {list.length === 0 && !adding ? (
        <EmptyState title="Chưa có địa chỉ" description="Thêm địa chỉ để đặt hàng nhanh hơn." />
      ) : (
        <ul className="grid gap-3 md:grid-cols-2">
          {list.map((address) =>
            address.addressID === editingId ? (
              <li key={address.addressID} className="rounded-2xl border border-border bg-card p-5 md:col-span-2">
                <p className="mb-4 font-semibold">Sửa địa chỉ</p>
                <AddressForm address={address} onSaved={() => setEditingId(null)} onCancel={() => setEditingId(null)} />
              </li>
            ) : (
              <li key={address.addressID} className="flex flex-col gap-3 rounded-2xl border border-border bg-card p-5">
                <div className="flex flex-wrap items-center gap-2 font-semibold">
                  {address.receiverName}
                  {address.isDefault ? <Badge tone="accent">Mặc định</Badge> : null}
                </div>
                <p className="text-sm text-muted-foreground">{address.receiverPhone}</p>
                <p className="flex-1 text-sm">{formatAddress(address)}</p>
                <div className="flex gap-2">
                  {address.countryId === VIETNAM_COUNTRY_ID ? (
                    <Button variant="outline" size="sm" onClick={() => setEditingId(address.addressID)}>
                      <Pencil /> Sửa
                    </Button>
                  ) : null}
                  {!address.isDefault ? (
                    <Button
                      variant="outline"
                      size="sm"
                      loading={setDefault.isPending && setDefault.variables === address.addressID}
                      onClick={() => setDefault.mutate(address.addressID)}
                    >
                      <Star /> Đặt mặc định
                    </Button>
                  ) : null}
                  <Button
                    variant="ghost"
                    size="sm"
                    loading={remove.isPending && remove.variables === address.addressID}
                    onClick={() => {
                      if (window.confirm("Xóa địa chỉ này?")) remove.mutate(address.addressID);
                    }}
                  >
                    <Trash2 /> Xóa
                  </Button>
                </div>
              </li>
            ),
          )}
        </ul>
      )}
    </div>
  );
}
