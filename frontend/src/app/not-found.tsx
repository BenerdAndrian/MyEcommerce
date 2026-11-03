import Link from "next/link";
import { Button } from "@/components/ui/button";
import { EmptyState } from "@/components/common/data-display";

export default function NotFound() {
  return (
    <main className="flex flex-1 items-center justify-center p-8">
      <EmptyState
        title="Không tìm thấy trang"
        description="Đường dẫn không tồn tại hoặc đã bị gỡ."
        action={
          <Button asChild variant="outline">
            <Link href="/">Về trang chủ</Link>
          </Button>
        }
      />
    </main>
  );
}
