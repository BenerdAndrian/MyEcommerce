import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ChatSettings } from "@/features/chat/chat-settings";
import { ModerationAccess } from "@/features/moderation/moderation-access";

export const metadata: Metadata = { title: "Cấu hình chat" };

export default function ChatSettingsPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Cấu hình chat" description="Quyền trả lời chat, giờ hỗ trợ và số liệu xử lý." />
      <ModerationAccess title="Chỉ quản trị viên cấu hình được chat">
        <ChatSettings />
      </ModerationAccess>
    </div>
  );
}
