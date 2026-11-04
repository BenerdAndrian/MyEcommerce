import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { CustomerChat } from "@/features/chat/customer-chat";

export const metadata: Metadata = { title: "Chat với cửa hàng" };

// /account/chat?order={id}: mở từ chi tiết đơn → tin đầu gắn đơn đó
async function Chat({ searchParams }: { searchParams: Promise<{ order?: string }> }) {
  const order = Number((await searchParams).order);
  return <CustomerChat orderId={Number.isInteger(order) && order > 0 ? order : undefined} />;
}

export default function ChatPage({ searchParams }: PageProps<"/account/chat">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Chat searchParams={searchParams as Promise<{ order?: string }>} />
    </Suspense>
  );
}
