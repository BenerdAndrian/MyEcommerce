"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { EmptyState } from "@/components/common/data-display";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import {
  useModerationComment,
  useModerationComments,
  useModerateComment,
  type ModerationComment,
} from "./moderation-api";

export function filterComments(rows: ModerationComment[], search: string, visibility: string, id?: number) {
  const term = search.trim().toLocaleLowerCase("vi");
  return rows
    .filter(
      (row) =>
        (!id || row.commentId === id) &&
        (visibility === "all" || row.isActive === (visibility === "visible")) &&
        (!term ||
          `${row.content} ${row.userName} ${row.productName} ${row.commentId}`.toLocaleLowerCase("vi").includes(term)),
    )
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || b.commentId - a.commentId);
}

export function CommentModeration() {
  const params = useSearchParams();
  const id = Number(params.get("comment")) || undefined;
  const comments = useModerationComments();
  const [search, setSearch] = useState("");
  const [visibility, setVisibility] = useState("all");
  const [page, setPage] = useState(1);
  const rows = filterComments(comments.data ?? [], search, visibility, id);
  const totalPages = Math.max(1, Math.ceil(rows.length / 20));
  const currentPage = Math.min(page, totalPages);
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-3">
        <Input
          aria-label="Tìm bình luận"
          placeholder="Nội dung, người viết, sản phẩm hoặc mã bình luận"
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          className="min-w-48 flex-1"
        />
        <Select
          aria-label="Hiển thị bình luận"
          value={visibility}
          onChange={(e) => {
            setVisibility(e.target.value);
            setPage(1);
          }}
          className="w-auto"
        >
          <option value="all">Mọi trạng thái</option>
          <option value="visible">Đang hiện</option>
          <option value="hidden">Đã ẩn</option>
        </Select>
        {id ? (
          <Button asChild variant="outline">
            <Link href="/admin/comments">Bỏ lọc #{id}</Link>
          </Button>
        ) : null}
      </div>
      {comments.isError ? <Alert tone="danger" title={errorMessage(comments.error)} /> : null}
      {comments.isPending ? <Skeleton className="h-48" /> : null}
      {comments.isSuccess && !rows.length ? <EmptyState title="Không tìm thấy bình luận" /> : null}
      {rows.slice((currentPage - 1) * 20, currentPage * 20).map((row) => (
        <CommentCard key={row.commentId} comment={row} />
      ))}
      <Pagination currentPage={currentPage} totalPages={totalPages} onPageChange={setPage} />
    </div>
  );
}

function CommentCard({ comment }: { comment: ModerationComment }) {
  const action = useModerateComment();
  const [expanded, setExpanded] = useState(false);
  const [reply, setReply] = useState("");
  return (
    <article className="space-y-3 rounded-2xl border border-border bg-card p-4 text-sm">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-semibold">
            #{comment.commentId} · {comment.userName}{" "}
            {comment.isShopComment ? <Badge tone="accent">Cửa hàng</Badge> : null}
          </p>
          <Link className="underline" href={`/products/${comment.productId}`}>
            {comment.productName || `Sản phẩm #${comment.productId}`}
          </Link>
          <p className="text-xs text-muted-foreground">{formatDateTime(comment.createdAt)}</p>
        </div>
        <Badge tone={comment.isActive ? "success" : "neutral"}>{comment.isActive ? "Đang hiện" : "Đã ẩn"}</Badge>
      </div>
      {comment.parentCommentId ? (
        <p>
          Trả lời{" "}
          <Link className="underline" href={`/admin/comments?comment=${comment.parentCommentId}`}>
            bình luận #{comment.parentCommentId}
          </Link>{" "}
          · chỉ xuất hiện công khai khi bình luận gốc đang hiện.
        </p>
      ) : null}
      <p className="whitespace-pre-wrap break-words">{comment.content}</p>
      {expanded ? <CommentPreview id={comment.commentId} /> : null}
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" size="sm" onClick={() => setExpanded(!expanded)}>
          {expanded ? "Thu gọn" : "Xem ảnh / trả lời"}
        </Button>
        <Button
          variant="outline"
          size="sm"
          disabled={action.isPending}
          onClick={() => action.mutate({ id: comment.commentId, kind: comment.isActive ? "hide" : "show" })}
        >
          {comment.isActive ? "Ẩn bình luận" : "Hiện bình luận"}
        </Button>
        <ConfirmButton
          disabled={action.isPending}
          loading={action.isPending}
          confirmLabel="Xóa cả bình luận và trả lời"
          onConfirm={() => action.mutate({ id: comment.commentId, kind: "delete" })}
        >
          Xóa
        </ConfirmButton>
      </div>
      {comment.isActive && !comment.parentCommentId ? (
        <form
          className="flex flex-wrap items-end gap-2"
          onSubmit={async (e) => {
            e.preventDefault();
            try {
              await action.mutateAsync({ id: comment.commentId, kind: "reply", content: reply });
              setReply("");
            } catch {
              /* Giữ nội dung khi lỗi. */
            }
          }}
        >
          <Textarea
            aria-label={`Trả lời bình luận #${comment.commentId}`}
            placeholder="Trả lời với tư cách cửa hàng"
            maxLength={200}
            value={reply}
            onChange={(e) => setReply(e.target.value)}
            className="min-h-16 flex-1"
          />
          <Button type="submit" size="sm" disabled={!reply.trim()} loading={action.isPending}>
            Gửi trả lời
          </Button>
        </form>
      ) : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </article>
  );
}

// Dùng lại tại chi tiết báo cáo; luôn đọc nội dung mới nhất, kể cả bình luận bị ẩn.
export function CommentPreview({ id }: { id: number }) {
  const detail = useModerationComment(id);
  if (detail.isPending) return <Skeleton className="h-24" />;
  if (detail.isError) return <Alert tone="warning" title={errorMessage(detail.error)} />;
  const row = detail.data;
  return (
    <div className="space-y-2 rounded-xl bg-muted p-3 text-sm">
      <p className="font-medium">
        {row.userName} · {row.isActive ? "Đang hiện" : "Đã ẩn"}
      </p>
      <p className="whitespace-pre-wrap break-words">{row.content}</p>
      <Link className="underline" href={`/products/${row.productId}`}>
        {row.productName}
      </Link>
      <div className="flex flex-wrap gap-2">
        {row.images.map((src, i) => (
          <a key={src} href={src} target="_blank" rel="noreferrer">
            {/* eslint-disable-next-line @next/next/no-img-element */}
            <img src={src} alt={`Ảnh bình luận ${i + 1}`} className="size-24 rounded-lg object-cover" />
          </a>
        ))}
      </div>
      {row.replies?.length ? (
        <ul className="space-y-2 border-l border-border pl-3">
          {row.replies.map((r) => (
            <li key={r.commentId}>
              <p className="font-medium">
                {r.userName}
                {r.isShopComment ? " · Cửa hàng" : ""}
              </p>
              <p className="whitespace-pre-wrap break-words">{r.content}</p>
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}
