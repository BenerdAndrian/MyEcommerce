"use client";

import Link from "next/link";
import { useState } from "react";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { attachmentUrl, ChatContextKind, ChatSenderKind, type ChatMessage } from "./chat-api";

// Một tin nhắn, dùng chung cho khách và nhân viên. viewer quyết định tin nào là "của mình" (bên phải):
// khách → tin của khách; nhân viên → tin của nhân viên. Tin hệ thống / tự động in nghiêng.
export function ChatBubble({ message, viewer }: { message: ChatMessage; viewer: "customer" | "staff" }) {
  const mine = viewer === "customer" ? message.kind === ChatSenderKind.Customer : message.kind === ChatSenderKind.Staff;
  const system = message.kind === ChatSenderKind.System || message.kind === ChatSenderKind.Bot;
  return (
    <div className={cn("flex", mine ? "justify-end" : "justify-start")}>
      <div
        className={cn(
          "max-w-[80%] space-y-1 rounded-2xl px-4 py-2 text-sm",
          mine ? "bg-ink text-ink-foreground" : system ? "bg-muted italic" : "bg-accent/40",
        )}
      >
        {message.unavailable ? <p className="italic opacity-70">Tin nhắn không còn hiển thị.</p> : null}
        {message.text ? <p className="whitespace-pre-line break-words">{message.text}</p> : null}
        <MessageContext message={message} viewer={viewer} />
        {message.attachments.map((a) => (
          <AttachmentLink key={a.id} id={a.id} />
        ))}
        <p className="text-[0.625rem] opacity-60">{formatDateTime(message.createdAt)}</p>
      </div>
    </div>
  );
}

// Ngữ cảnh của tin (đơn hàng / đổi trả / sản phẩm): nhân viên bấm mở đúng màn quản trị
function MessageContext({ message, viewer }: { message: ChatMessage; viewer: "customer" | "staff" }) {
  if (message.contextKind === null || !message.contextId) return null;
  const id = message.contextId;
  const target =
    message.contextKind === ChatContextKind.Order
      ? { label: `Về đơn #${id}`, href: viewer === "staff" ? `/admin/orders/${id}` : `/account/orders/${id}` }
      : message.contextKind === ChatContextKind.AfterSale
        ? {
            label: `Về yêu cầu đổi / trả #${id}`,
            href: viewer === "staff" ? `/admin/after-sales/${id}` : `/account/returns/${id}`,
          }
        : message.contextKind === ChatContextKind.Product
          ? { label: `Về sản phẩm #${id}`, href: `/products/${id}` }
          : null;
  if (!target) return null;
  return (
    <Link href={target.href} className="block text-xs underline underline-offset-4 opacity-80">
      {target.label}
    </Link>
  );
}

function AttachmentLink({ id }: { id: number }) {
  const [error, setError] = useState<string | null>(null);
  return (
    <button
      type="button"
      className="block text-xs font-semibold underline underline-offset-4"
      onClick={async () => {
        setError(null);
        try {
          window.open(await attachmentUrl(id), "_blank", "noopener");
        } catch (e) {
          setError(errorMessage(e));
        }
      }}
    >
      Xem ảnh đính kèm{error ? ` (${error})` : ""}
    </button>
  );
}
