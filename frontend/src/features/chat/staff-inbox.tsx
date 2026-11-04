"use client";

import { Ban, ImagePlus, MessagesSquare, Paperclip, Send } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { ChatSenderKind, flattenMessages } from "./chat-api";
import { ChatBubble } from "./chat-bubble";
import {
  ChatStatus,
  conversationActions,
  hasUnread,
  useStaffChatAction,
  useStaffConversation,
  useStaffMessages,
  useStaffQueue,
  useStaffSend,
  type StaffConversation,
} from "./staff-chat-api";

const TABS = [
  { label: "Chờ nhận", status: ChatStatus.Pending },
  { label: "Đang mở", status: ChatStatus.Open },
  { label: "Đã đóng", status: ChatStatus.Closed },
  { label: "Tất cả", status: null },
] as const;

const MAX_FILES = 3;

// Hộp chat nhân viên: cột trái hàng chờ (tab trạng thái, chấm = có tin chưa đọc), cột phải hội thoại đang chọn (?id=).
// Hỏi lại 8 giây/lần khi trang đang mở (chưa nối realtime qua BFF).
export function StaffInbox() {
  const params = useSearchParams();
  const router = useRouter();
  const selectedId = Number(params.get("id")) || null;
  const tab = TABS.find((entry) => String(entry.status) === params.get("status")) ?? TABS[0];
  const queue = useStaffQueue(tab.status);

  const go = (patch: { id?: number | null; status?: number | null }) => {
    const next = new URLSearchParams(params);
    if (patch.status !== undefined) next.set("status", String(patch.status));
    if (patch.id !== undefined) {
      if (patch.id === null) next.delete("id");
      else next.set("id", String(patch.id));
    }
    router.replace(`/admin/chat?${next}`, { scroll: false });
  };

  return (
    <div className="grid min-h-[70vh] grid-cols-1 gap-4 lg:grid-cols-[320px_1fr]">
      <section aria-label="Hàng chờ" className="flex flex-col rounded-2xl border border-border bg-card">
        <div className="flex gap-1 overflow-x-auto border-b border-border p-2" role="tablist">
          {TABS.map((entry) => (
            <button
              key={entry.label}
              type="button"
              role="tab"
              aria-selected={entry === tab}
              onClick={() => go({ status: entry.status, id: null })}
              className={cn(
                "whitespace-nowrap rounded-full px-3 py-1.5 text-xs font-semibold",
                entry === tab ? "bg-ink text-ink-foreground" : "hover:bg-muted",
              )}
            >
              {entry.label}
            </button>
          ))}
        </div>
        <div className="flex-1 overflow-y-auto">
          {queue.isPending ? (
            <Skeleton className="m-3 h-40" />
          ) : queue.isError ? (
            <Alert tone="danger" className="m-3" title={errorMessage(queue.error)} />
          ) : queue.data.length === 0 ? (
            <p className="p-6 text-center text-sm text-muted-foreground">Không có hội thoại nào.</p>
          ) : (
            <ul className="divide-y divide-border">
              {queue.data.map((c) => (
                <li key={c.id}>
                  <QueueRow conversation={c} selected={c.id === selectedId} onSelect={() => go({ id: c.id })} />
                </li>
              ))}
            </ul>
          )}
        </div>
      </section>

      {selectedId ? (
        <ConversationPane key={selectedId} id={selectedId} />
      ) : (
        <EmptyState
          icon={MessagesSquare}
          title="Chọn một hội thoại"
          description="Nhận hội thoại đang chờ để trả lời khách."
        />
      )}
    </div>
  );
}

function QueueRow({
  conversation: c,
  selected,
  onSelect,
}: {
  conversation: StaffConversation;
  selected: boolean;
  onSelect: () => void;
}) {
  const unread = hasUnread(c);
  return (
    <button
      type="button"
      onClick={onSelect}
      aria-current={selected || undefined}
      className={cn("flex w-full flex-col gap-1 p-3 text-left text-sm", selected ? "bg-accent/20" : "hover:bg-muted")}
    >
      <span className="flex items-center gap-2">
        {unread ? <span className="size-2 shrink-0 rounded-full bg-danger" aria-label="Có tin chưa đọc" /> : null}
        <span className={cn("truncate", unread && "font-semibold")}>
          {c.customerName ?? `Khách #${c.customerUserId}`}
        </span>
        <span className="ml-auto shrink-0 text-[0.6875rem] text-muted-foreground">
          {formatDateTime(c.lastMessageAt)}
        </span>
      </span>
      <span className="line-clamp-1 text-xs text-muted-foreground">
        {c.lastMessageKind === ChatSenderKind.Staff ? "Bạn: " : ""}
        {c.lastMessageText ?? (c.lastMessageId ? "Ảnh / tin không hiển thị" : "Chưa có tin")}
      </span>
      <span className="flex flex-wrap gap-1">
        {c.assignedUserName ? <Badge>{c.assignedUserName}</Badge> : <Badge tone="warning">Chưa ai nhận</Badge>}
        {c.blocked ? <Badge tone="danger">Đã chặn</Badge> : null}
      </span>
    </button>
  );
}

function ConversationPane({ id }: { id: number }) {
  const { user } = useSession();
  const conversation = useStaffConversation(id);
  const messages = useStaffMessages(id);
  const action = useStaffChatAction(id);
  const bottom = useRef<HTMLDivElement>(null);
  const list = flattenMessages(messages.data?.pages);
  const lastId = list.at(-1)?.id;
  const readUpTo = conversation.data?.lastReadMessageId ?? 0;

  useEffect(() => {
    bottom.current?.scrollIntoView({ block: "end" });
  }, [lastId]);

  // Đã mở hội thoại → đánh dấu đọc tới tin mới nhất (backend chỉ cho dấu đọc tiến lên)
  const { mutate } = action;
  useEffect(() => {
    if (lastId && lastId > readUpTo) mutate({ kind: "read", messageId: lastId });
  }, [lastId, readUpTo, mutate]);

  if (conversation.isPending) return <Skeleton className="h-96" />;
  if (conversation.isError) return <Alert tone="danger" title={errorMessage(conversation.error)} />;
  const c = conversation.data;
  const me = { id: user?.id ?? 0, isAdmin: user ? hasRole(user.roles, "Admin") : false };
  const can = conversationActions(c, me);

  return (
    <section aria-label="Hội thoại" className="flex h-[75vh] flex-col rounded-2xl border border-border bg-card">
      <header className="flex flex-wrap items-center gap-3 border-b border-border p-4">
        <div className="min-w-0 flex-1">
          <p className="truncate font-semibold">
            {c.customerUserId ? (
              <Link href={`/admin/users/${c.customerUserId}`} className="hover:underline">
                {c.customerName ?? `Khách #${c.customerUserId}`}
              </Link>
            ) : (
              "Khách đã đóng tài khoản"
            )}
          </p>
          <p className="text-xs text-muted-foreground">
            {c.status === ChatStatus.Closed
              ? "Đã đóng"
              : c.assignedUserName
                ? `Đang phụ trách: ${c.assignedUserName}`
                : "Đang chờ nhân viên nhận"}
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {can.canClaim ? (
            <Button size="sm" loading={action.isPending} onClick={() => action.mutate({ kind: "claim" })}>
              Nhận hội thoại
            </Button>
          ) : null}
          {can.canTakeOver ? (
            <Button
              size="sm"
              variant="outline"
              loading={action.isPending}
              onClick={() => action.mutate({ kind: "takeOver", storeId: c.storeId, userId: me.id })}
            >
              Nhận thay
            </Button>
          ) : null}
          {can.canRelease ? (
            <Button
              size="sm"
              variant="outline"
              loading={action.isPending}
              onClick={() => action.mutate({ kind: "release", storeId: c.storeId })}
            >
              Trả về hàng chờ
            </Button>
          ) : null}
          {can.canClose ? (
            <ConfirmButton
              loading={action.isPending}
              confirmLabel="Xác nhận đóng"
              onConfirm={() => action.mutate({ kind: "close" })}
            >
              Đóng hội thoại
            </ConfirmButton>
          ) : null}
          {can.canBlock ? (
            <ConfirmButton
              loading={action.isPending}
              confirmLabel={c.blocked ? "Xác nhận bỏ chặn" : "Xác nhận chặn"}
              onConfirm={() => action.mutate({ kind: "block", blocked: !c.blocked })}
            >
              <Ban /> {c.blocked ? "Bỏ chặn" : "Chặn khách"}
            </ConfirmButton>
          ) : null}
        </div>
      </header>
      {action.isError && action.variables?.kind !== "read" ? (
        <Alert tone="danger" className="m-3" title={errorMessage(action.error)} />
      ) : null}

      <div className="flex-1 space-y-3 overflow-y-auto p-4">
        {messages.hasNextPage ? (
          <div className="text-center">
            <Button
              variant="ghost"
              size="sm"
              loading={messages.isFetchingNextPage}
              onClick={() => messages.fetchNextPage()}
            >
              Xem tin cũ hơn
            </Button>
          </div>
        ) : null}
        {messages.isPending ? <Skeleton className="h-32" /> : null}
        {list.map((m) => (
          <ChatBubble key={m.id} message={m} viewer="staff" />
        ))}
        {c.customerReadMessageId > 0 && lastId && c.customerReadMessageId >= lastId ? (
          <p className="text-right text-[0.6875rem] text-muted-foreground">Khách đã xem</p>
        ) : null}
        <div ref={bottom} />
      </div>

      {can.canReply ? (
        <Composer id={id} />
      ) : (
        <p className="border-t border-border p-4 text-center text-sm text-muted-foreground">
          {c.status === ChatStatus.Closed
            ? "Hội thoại đã đóng; khách nhắn tin mới sẽ mở lại vào hàng chờ."
            : "Nhận hội thoại để trả lời khách."}
        </p>
      )}
    </section>
  );
}

function Composer({ id }: { id: number }) {
  const send = useStaffSend(id);
  const [text, setText] = useState("");
  const [files, setFiles] = useState<File[]>([]);
  // Khóa của tin đang soạn: giữ nguyên khi gửi lại sau lỗi, đổi sau khi gửi xong
  const [clientKey, setClientKey] = useState(() => crypto.randomUUID());

  const submit = async () => {
    if (!text.trim() && files.length === 0) return;
    try {
      await send.mutateAsync({ clientKey, text, files });
      setText("");
      setFiles([]);
      setClientKey(crypto.randomUUID());
    } catch {
      // lỗi hiện dưới ô nhập; giữ clientKey để gửi lại không tạo tin trùng
    }
  };

  return (
    <footer className="space-y-2 border-t border-border p-3">
      {send.isError ? <p className="text-xs text-danger">{errorMessage(send.error)}</p> : null}
      <div className="flex items-end gap-2">
        <label
          className="flex size-10 shrink-0 cursor-pointer items-center justify-center rounded-full hover:bg-muted"
          aria-label="Đính kèm ảnh"
        >
          <ImagePlus className="size-5" />
          <input
            type="file"
            accept="image/*"
            multiple
            className="sr-only"
            onChange={(e) => setFiles(Array.from(e.target.files ?? []).slice(0, MAX_FILES))}
          />
        </label>
        <Textarea
          aria-label="Trả lời khách"
          placeholder="Nhập trả lời… (Enter để gửi, Shift+Enter xuống dòng)"
          className="min-h-10 flex-1"
          maxLength={4000}
          value={text}
          onChange={(e) => setText(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter" && !e.shiftKey) {
              e.preventDefault();
              void submit();
            }
          }}
        />
        <Button
          size="icon"
          aria-label="Gửi"
          loading={send.isPending}
          disabled={!text.trim() && files.length === 0}
          onClick={submit}
        >
          <Send />
        </Button>
      </div>
      {files.length > 0 ? (
        <p className="flex items-center gap-1 text-xs text-muted-foreground">
          <Paperclip className="size-3" /> {files.length} ảnh đính kèm
        </p>
      ) : null}
    </footer>
  );
}
