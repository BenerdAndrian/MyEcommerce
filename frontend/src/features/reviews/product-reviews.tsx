"use client";

import { ImagePlus, MessageSquare, Star, ThumbsUp, Trash2 } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { shopName } from "@/lib/shop";
import { ReportButton } from "@/features/reports/report-button";
import { useRequireLogin } from "@/features/auth/login-required";
import {
  ratingSummary,
  useCommentActions,
  useCommentImages,
  useProductComments,
  useProductRatings,
  useRateProduct,
  type ProductComment,
} from "./reviews-api";

const MAX_CONTENT = 200;
const MAX_IMAGES = 5;

// Khu "Đánh giá" ở trang sản phẩm: tóm tắt sao, chấm sao của tôi, bình luận + trả lời 1 cấp + ảnh + thích
export function ProductReviews({ productId }: { productId: number }) {
  const { user } = useSession();
  const requireLogin = useRequireLogin();
  const ratings = useProductRatings(productId);
  const comments = useProductComments(productId);
  const summary = ratingSummary(ratings.data ?? []);
  const canWrite = user !== null && hasRole(user.roles, "Customer", "Admin");

  return (
    <section className="space-y-6" aria-labelledby="reviews-heading">
      <h2 id="reviews-heading" className="display text-3xl">
        Đánh giá
      </h2>
      <ReportButton targetType={2} targetId={productId} />

      <div className="grid grid-cols-1 gap-6 md:grid-cols-[260px_1fr]">
        <div className="space-y-3 rounded-2xl border border-border bg-card p-5">
          {ratings.isPending ? (
            <Skeleton className="h-28" />
          ) : (
            <>
              <p className="flex items-baseline gap-2">
                <span className="display text-5xl">{summary.total > 0 ? summary.average.toFixed(1) : "—"}</span>
                <span className="text-sm text-muted-foreground">/ 5 · {summary.total} đánh giá</span>
              </p>
              <Stars value={Math.round(summary.average)} />
              <ul className="space-y-1 text-xs">
                {summary.counts.map(({ star, count }) => (
                  <li key={star} className="flex items-center gap-2">
                    <span className="w-6">{star}★</span>
                    <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-muted">
                      <span
                        className="block h-full bg-ink"
                        style={{ width: summary.total ? `${(count / summary.total) * 100}%` : 0 }}
                      />
                    </span>
                    <span className="w-6 text-right text-muted-foreground">{count}</span>
                  </li>
                ))}
              </ul>
            </>
          )}
          {user ? (
            hasRole(user.roles, "Customer") ? (
              <MyRating productId={productId} userName={user.userName} />
            ) : null
          ) : (
            <button
              type="button"
              onClick={() => requireLogin("Đăng nhập để đánh giá sản phẩm bạn đã mua.")}
              className="text-sm font-semibold underline-offset-4 hover:underline"
            >
              Đăng nhập để đánh giá
            </button>
          )}
        </div>

        <div className="space-y-4">
          {canWrite ? <CommentForm productId={productId} /> : null}
          {comments.isPending ? (
            <Skeleton className="h-32" />
          ) : comments.isError ? (
            <Alert tone="danger" title={errorMessage(comments.error)} />
          ) : comments.data.length === 0 ? (
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <MessageSquare className="size-4" /> Chưa có bình luận. Người đã mua sản phẩm có thể chia sẻ cảm nhận.
            </p>
          ) : (
            <ul className="space-y-4">
              {comments.data.map((comment) => (
                <li key={comment.commentId}>
                  <CommentItem
                    comment={comment}
                    productId={productId}
                    canReply={canWrite}
                    myName={user?.userName ?? null}
                  />
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
}

function Stars({ value, onPick, busy }: { value: number; onPick?: (score: number) => void; busy?: boolean }) {
  return (
    <span
      className="flex gap-0.5"
      role={onPick ? "radiogroup" : undefined}
      aria-label={onPick ? "Chấm sao" : `${value} trên 5 sao`}
    >
      {[1, 2, 3, 4, 5].map((star) =>
        onPick ? (
          <button
            key={star}
            type="button"
            role="radio"
            aria-checked={value === star}
            aria-label={`${star} sao`}
            disabled={busy}
            onClick={() => onPick(star)}
          >
            <Star className={cn("size-6", star <= value ? "fill-ink text-ink" : "text-muted-foreground")} />
          </button>
        ) : (
          <Star
            key={star}
            className={cn("size-4", star <= value ? "fill-ink text-ink" : "text-muted-foreground")}
            aria-hidden
          />
        ),
      )}
    </span>
  );
}

// Sao của khách đang đăng nhập (danh sách công khai chỉ có tên người chấm → nhận ra bằng tên đăng nhập)
function MyRating({ productId, userName }: { productId: number; userName: string }) {
  const ratings = useProductRatings(productId);
  const rate = useRateProduct(productId);
  const mine = ratings.data?.find((r) => r.username === userName) ?? null;

  return (
    <div className="space-y-1 border-t border-border pt-3">
      <p className="text-xs font-semibold uppercase tracking-wider">
        {mine ? "Đánh giá của bạn" : "Chấm sao sản phẩm"}
      </p>
      <Stars
        value={mine?.score ?? 0}
        busy={rate.isPending}
        onPick={(score) => rate.mutate({ score, existingId: mine?.ratingID ?? null })}
      />
      {rate.isError ? <p className="text-xs text-danger">{errorMessage(rate.error)}</p> : null}
    </div>
  );
}

function CommentForm({ productId }: { productId: number }) {
  const actions = useCommentActions(productId);
  const [content, setContent] = useState("");
  const [images, setImages] = useState<File[]>([]);

  const submit = async () => {
    try {
      await actions.mutateAsync({ kind: "create", content, images });
      setContent("");
      setImages([]);
    } catch {
      // lỗi hiện bên dưới
    }
  };

  return (
    <div className="space-y-2 rounded-2xl border border-border bg-card p-4">
      <Textarea
        aria-label="Bình luận"
        placeholder="Chia sẻ cảm nhận của bạn về sản phẩm (đã mua mới bình luận được)"
        maxLength={MAX_CONTENT}
        value={content}
        onChange={(e) => setContent(e.target.value)}
      />
      <div className="flex flex-wrap items-center justify-between gap-2">
        <label className="flex cursor-pointer items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
          <ImagePlus className="size-4" />
          {images.length > 0 ? `${images.length} ảnh` : "Thêm ảnh"}
          <input
            type="file"
            accept="image/*"
            multiple
            className="sr-only"
            onChange={(e) => setImages(Array.from(e.target.files ?? []).slice(0, MAX_IMAGES))}
          />
        </label>
        <span className="flex items-center gap-3">
          <span className="text-xs text-muted-foreground">
            {content.trim().length}/{MAX_CONTENT}
          </span>
          <Button
            size="sm"
            disabled={!content.trim()}
            loading={actions.isPending && actions.variables?.kind === "create"}
            onClick={submit}
          >
            Gửi bình luận
          </Button>
        </span>
      </div>
      {actions.isError && actions.variables?.kind === "create" ? (
        <Alert tone="danger" title={errorMessage(actions.error)} />
      ) : null}
    </div>
  );
}

function CommentItem({
  comment,
  productId,
  canReply,
  myName,
  isReply,
}: {
  comment: ProductComment;
  productId: number;
  canReply: boolean;
  myName: string | null;
  isReply?: boolean;
}) {
  const actions = useCommentActions(productId);
  const [showImages, setShowImages] = useState(false);
  const [replying, setReplying] = useState(false);
  const [reply, setReply] = useState("");
  const images = useCommentImages(comment.commentId, showImages);
  const mine = myName !== null && comment.userName === myName && !comment.isShopComment;
  const busy = actions.isPending;

  return (
    <article className={cn("space-y-2", !isReply && "rounded-2xl border border-border bg-card p-4")}>
      <header className="flex flex-wrap items-center gap-2 text-sm">
        <span className="font-semibold">{comment.isShopComment ? shopName : comment.userName}</span>
        {comment.isShopComment ? <Badge tone="accent">Cửa hàng</Badge> : null}
        <span className="text-xs text-muted-foreground">{formatDateTime(comment.createdAt)}</span>
      </header>
      <p className="whitespace-pre-line text-sm">{comment.content}</p>

      {comment.imageCount > 0 ? (
        showImages ? (
          images.isPending ? (
            <Skeleton className="h-20" />
          ) : (
            <ul className="flex flex-wrap gap-2">
              {(images.data ?? []).map((src) => (
                <li key={src}>
                  <a href={src} target="_blank" rel="noreferrer">
                    {/* Ảnh bình luận nằm ở máy chủ ảnh của shop: hiện nguyên bản, không qua tối ưu ảnh */}
                    {/* eslint-disable-next-line @next/next/no-img-element */}
                    <img src={src} alt="Ảnh bình luận" className="size-20 rounded-lg object-cover" />
                  </a>
                </li>
              ))}
            </ul>
          )
        ) : (
          <button
            type="button"
            className="text-xs font-semibold underline-offset-4 hover:underline"
            onClick={() => setShowImages(true)}
          >
            Xem {comment.imageCount} ảnh
          </button>
        )
      ) : null}

      <div className="flex flex-wrap items-center gap-3 text-xs">
        <button
          type="button"
          disabled={busy || myName === null}
          className="flex items-center gap-1 text-muted-foreground hover:text-foreground disabled:opacity-60"
          onClick={() => actions.mutate({ kind: "like", commentId: comment.commentId })}
        >
          <ThumbsUp className="size-3.5" /> Hữu ích ({comment.likeCount})
        </button>
        {canReply && !isReply ? (
          <button
            type="button"
            className="text-muted-foreground hover:text-foreground"
            onClick={() => setReplying((v) => !v)}
          >
            Trả lời
          </button>
        ) : null}
        {mine ? (
          <button
            type="button"
            disabled={busy}
            className="flex items-center gap-1 text-muted-foreground hover:text-danger"
            onClick={() => {
              if (window.confirm("Xóa bình luận này?"))
                actions.mutate({ kind: "delete", commentId: comment.commentId });
            }}
          >
            <Trash2 className="size-3.5" /> Xóa
          </button>
        ) : null}
      </div>
      {actions.isError && actions.variables?.kind !== "create" ? (
        <p className="text-xs text-danger">{errorMessage(actions.error)}</p>
      ) : null}
      <ReportButton targetType={1} targetId={comment.commentId} own={myName === comment.userName} />

      {replying ? (
        <div className="flex gap-2">
          <Textarea
            aria-label="Trả lời"
            className="min-h-16"
            maxLength={MAX_CONTENT}
            value={reply}
            onChange={(e) => setReply(e.target.value)}
          />
          <Button
            size="sm"
            className="self-end"
            disabled={!reply.trim()}
            loading={busy && actions.variables?.kind === "reply"}
            onClick={async () => {
              try {
                await actions.mutateAsync({ kind: "reply", parentId: comment.commentId, content: reply });
                setReply("");
                setReplying(false);
              } catch {
                // lỗi hiện ở trên
              }
            }}
          >
            Gửi
          </Button>
        </div>
      ) : null}

      {comment.replies.length > 0 ? (
        <ul className="space-y-3 border-l-2 border-border pl-4">
          {comment.replies.map((r) => (
            <li key={r.commentId}>
              <CommentItem comment={r} productId={productId} canReply={false} myName={myName} isReply />
            </li>
          ))}
        </ul>
      ) : null}
    </article>
  );
}
