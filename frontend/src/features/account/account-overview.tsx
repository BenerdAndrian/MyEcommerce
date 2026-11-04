"use client";

import { MapPin, Package } from "lucide-react";
import Link from "next/link";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { formatDate } from "@/lib/format";
import { formatAddress, useAddresses } from "./address-api";
import { useProfile } from "./profile-api";

// Trang tổng quan tài khoản: thông tin cá nhân, trạng thái xác thực email, địa chỉ mặc định, lối tắt
export function AccountOverview() {
  const profile = useProfile();
  const addresses = useAddresses();

  if (profile.isPending) return <Skeleton className="h-48" />;
  if (profile.isError) return <Alert tone="danger" title={errorMessage(profile.error)} />;

  const me = profile.data;
  const defaultAddress = addresses.data?.find((address) => address.isDefault) ?? addresses.data?.[0];

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Xin chào</p>
        <h1 className="display text-4xl">{me.fullName || me.userName}</h1>
      </header>

      {me.deletionScheduledAt ? (
        <Alert tone="warning" title={`Tài khoản sẽ bị xóa vào ${formatDate(me.deletionScheduledAt)}.`}>
          Đăng nhập lại trước thời điểm này sẽ hủy yêu cầu xóa.
        </Alert>
      ) : null}

      <div className="grid gap-4 md:grid-cols-2">
        <section className="space-y-3 rounded-2xl border border-border bg-card p-5">
          <p className="eyebrow">Thông tin</p>
          <dl className="space-y-2 text-sm">
            <Info label="Tên đăng nhập" value={me.userName} />
            <div className="flex justify-between gap-4">
              <dt className="text-muted-foreground">Email</dt>
              <dd className="flex items-center gap-2 text-right">
                {me.email ?? "—"}
                {me.email ? (
                  me.emailConfirmedAt ? (
                    <Badge tone="success">Đã xác thực</Badge>
                  ) : (
                    <Link href="/account/security" title="Xác thực email">
                      <Badge tone="warning">Chưa xác thực</Badge>
                    </Link>
                  )
                ) : null}
              </dd>
            </div>
            <Info label="Số điện thoại" value={me.phoneNumber ?? "—"} />
            <Info label="Thành viên từ" value={formatDate(me.createdAt)} />
          </dl>
        </section>

        <section className="space-y-3 rounded-2xl border border-border bg-card p-5">
          <p className="eyebrow">Địa chỉ mặc định</p>
          {addresses.isPending ? (
            <Skeleton className="h-16" />
          ) : defaultAddress ? (
            <div className="space-y-1 text-sm">
              <p className="font-semibold">
                {defaultAddress.receiverName} · {defaultAddress.receiverPhone}
              </p>
              <p className="text-muted-foreground">{formatAddress(defaultAddress)}</p>
            </div>
          ) : (
            <p className="text-sm text-muted-foreground">Chưa có địa chỉ giao hàng.</p>
          )}
          <Link
            href="/account/addresses"
            className="inline-block text-sm font-semibold underline-offset-4 hover:underline"
          >
            Quản lý sổ địa chỉ
          </Link>
        </section>
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <Shortcut
          href="/account/orders"
          icon={Package}
          title="Đơn hàng của tôi"
          text="Theo dõi, hủy, xác nhận đã nhận"
        />
        <Shortcut href="/account/addresses" icon={MapPin} title="Sổ địa chỉ" text="Thêm địa chỉ, đặt mặc định" />
      </div>
    </div>
  );
}

function Info({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right">{value}</dd>
    </div>
  );
}

function Shortcut({
  href,
  icon: Icon,
  title,
  text,
}: {
  href: string;
  icon: React.ComponentType<{ className?: string }>;
  title: string;
  text: string;
}) {
  return (
    <Link href={href} className="group flex items-center gap-4 rounded-2xl bg-ink p-5 text-ink-foreground">
      <span className="flex size-11 items-center justify-center rounded-full bg-accent text-accent-foreground transition-transform group-hover:scale-110">
        <Icon className="size-5" />
      </span>
      <span>
        <span className="block font-semibold">{title}</span>
        <span className="text-sm text-ink-foreground/60">{text}</span>
      </span>
    </Link>
  );
}
