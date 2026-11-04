"use client";

import { ImagePlus, MessagesSquare, Paperclip, Send } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { shopName } from "@/lib/shop";
import {
  attachmentUrl,
  ChatContextKind,
  ChatSenderKind,
  flattenMessages,
  useMyConversation,
  useMyMessages,
  useSendMessage,
  type ChatMessage,
} from "./chat-api";

const MAX_FILES = 3;

// Trang chat với shop. orderId (tùy chọn): tin đầu gắn ngữ cảnh đơn hàng để nhân viên mở đúng đơn.
export function CustomerChat({ orderId }: { orderId?: number }) {
  const conversation = useMyConversation();
  const enabled = conversation.data !== undefined && conversation.data !== "disabled";
  const messages = useMyMessages(enabled && conversation.data !== null);
  const send = useSendMessage();
  const [text, setText] = useState("");
  const [files, setFiles] = useState<File[]>([]);
  // Khóa của tin đang soạn: giữ nguyên khi gửi lại sau lỗi, đổi sau khi gửi xong
  const [clientKey, setClientKey] = useState(() => crypto.randomUUID());
  const [contextSent, setContextSent] = useState(false);
  const bottom = useRef<HTMLDivElement>(null);

  const list = flattenMessages(messages.data?.pages);
  const lastId = list.at(-1)?.id;
  useEffect(() => {
    bottom.current?.scrollIntoView({ block: "end" });
  }, [lastId]);

  if (conversation.isPending) return <Skeleton className="h-96" />;
  if (conversation.data === "disabled") {
    return <EmptyState icon={MessagesSquare} title="Cửa hàng chưa mở chat" description="Bạn có thể liên hệ qua email hoặc số điện thoại của cửa hàng." />;
  }
  if (conversation.isError) return <Alert tone="danger" title={errorMessage(conversation.error)} />;
  const blocked = conversation.data?.blocked ?? false;

  const submit = async () => {
    if (!text.trim() && files.length === 0) return;
    try {
      await send.mutateAsync({
        clientKey,
        text,
        files,
        ...(orderId && !contextSent ? { contextKind: ChatContextKind.Order, contextId: orderId } : {}),
      });
      setText("");
      setFiles([]);
      setClientKey(crypto.randomUUID());
      setContextSent(true);
      if (conversation.data === null) await conversation.refetch();
    } catch {
      // lỗi hiện dưới ô nhập; giữ clientKey để gửi lại không tạo tin trùng
    }
  };

  return (
    <div className="flex h-[70vh] flex-col rounded-2xl border border-border bg-card">
      <header className="flex items-center gap-3 border-b border-border p-4">
        <span className="flex size-10 items-center justify-center rounded-full bg-ink text-ink-foreground">
          <MessagesSquare className="size-5" />
        </span>
        <div>
          <p className="font-semibold">{shopName}</p>
          <p className="text-xs text-muted-foreground">
            {orderId ? `Hỏi về đơn #${orderId}` : "Nhân viên sẽ trả lời trong giờ hỗ trợ"}
          </p>
        </div>
      </header>

      <div className="flex-1 space-y-3 overflow-y-auto p-4">
        {messages.hasNextPage ? (
          <div className="text-center">
            <Button variant="ghost" size="sm" loading={messages.isFetchingNextPage} onClick={() => messages.fetchNextPage()}>
              Xem tin cũ hơn
            </Button>
          </div>
        ) : null}
        {list.length === 0 ? (
          <p className="py-10 text-center text-sm text-muted-foreground">Gửi tin đầu tiên để bắt đầu trò chuyện với cửa hàng.</p>
        ) : (
          list.map((m) => <Bubble key={m.id} message={m} />)
        )}
        <div ref={bottom} />
      </div>

      <footer className="space-y-2 border-t border-border p-3">
        {blocked ? <Alert tone="warning" title="Bạn tạm thời không gửi được tin nhắn." /> : null}
        {send.isError ? <p className="text-xs text-danger">{errorMessage(send.error)}</p> : null}
        <div className="flex items-end gap-2">
          <label className="flex size-10 shrink-0 cursor-pointer items-center justify-center rounded-full hover:bg-muted" aria-label="Đính kèm ảnh">
            <ImagePlus className="size-5" />
            <input
              type="file"
              accept="image/*"
              multiple
              className="sr-only"
              disabled={blocked}
              onChange={(e) => setFiles(Array.from(e.target.files ?? []).slice(0, MAX_FILES))}
            />
          </label>
          <Textarea
            aria-label="Tin nhắn"
            placeholder="Nhập tin nhắn…"
            className="min-h-10 flex-1"
            maxLength={4000}
            disabled={blocked}
            value={text}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && !e.shiftKey) {
                e.preventDefault();
                void submit();
              }
            }}
          />
          <Button size="icon" aria-label="Gửi" loading={send.isPending} disabled={blocked || (!text.trim() && files.length === 0)} onClick={submit}>
            <Send />
          </Button>
        </div>
        {files.length > 0 ? (
          <p className="flex items-center gap-1 text-xs text-muted-foreground">
            <Paperclip className="size-3" /> {files.length} ảnh đính kèm
          </p>
        ) : null}
      </footer>
    </div>
  );
}

function Bubble({ message }: { message: ChatMessage }) {
  const mine = message.kind === ChatSenderKind.Customer;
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
        {message.text ? <p className="whitespace-pre-line">{message.text}</p> : null}
        {message.contextKind === ChatContextKind.Order && message.contextId ? (
          <p className="text-xs opacity-70">Về đơn #{message.contextId}</p>
        ) : null}
        {message.attachments.map((a) => (
          <AttachmentLink key={a.id} id={a.id} />
        ))}
        <p className="text-[0.625rem] opacity-60">{formatDateTime(message.createdAt)}</p>
      </div>
    </div>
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
