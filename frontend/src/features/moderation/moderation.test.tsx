import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { ReportForm } from "@/features/reports/report-button";
import type { Report } from "@/features/reports/reports-api";
import { ReportResolution } from "./report-detail";

function mount(children: React.ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(<QueryClientProvider client={client}>{children}</QueryClientProvider>);
  return client;
}
const report: Report = {
  reportId: 17,
  targetType: 1,
  targetId: 90,
  status: 0,
  createdAt: "2026-11-04T08:00:00Z",
  reporterCount: 1,
  reporters: [],
  resolvedAt: null,
  resolvedByUserId: null,
  resolvedByUserName: null,
  resolutionNote: null,
};
afterEach(() => vi.restoreAllMocks());

describe("report workflow", () => {
  it("submits free text with the correct target and exposes the tracking link", async () => {
    vi.spyOn(api, "GET").mockResolvedValue({ data: [], response: new Response() } as never);
    const post = vi.spyOn(api, "POST").mockResolvedValue({ data: { reportId: 17 }, response: new Response() } as never);
    const user = userEvent.setup();
    mount(<ReportForm targetType={2} targetId={44} />);
    await user.click(screen.getByRole("button", { name: "Gửi báo cáo" }));
    expect(post).not.toHaveBeenCalled();
    expect(screen.getByRole("alert")).toHaveTextContent("Hãy chọn lý do");
    await user.type(screen.getByLabelText("Mô tả báo cáo"), "  Sai thông tin  ");
    await user.click(screen.getByRole("button", { name: "Gửi báo cáo" }));
    await screen.findByRole("link", { name: /Theo dõi/ });
    expect(post).toHaveBeenCalledWith("/api/reports", {
      body: { targetType: 2, targetId: 44, reportReasonTemplateId: undefined, data: "Sai thông tin" },
    });
  });
  it("submits a selected reason without requiring extra text", async () => {
    vi.spyOn(api, "GET").mockResolvedValue({
      data: [{ reportReasonTemplateId: 6, reportTitle: "Spam", message: "Nội dung quảng cáo" }],
      response: new Response(),
    } as never);
    const post = vi.spyOn(api, "POST").mockResolvedValue({ data: { reportId: 17 }, response: new Response() } as never);
    const user = userEvent.setup();
    mount(<ReportForm targetType={1} targetId={90} />);
    await screen.findByRole("option", { name: "Spam" });
    await user.selectOptions(screen.getByLabelText("Lý do báo cáo"), "6");
    await user.click(screen.getByRole("button", { name: "Gửi báo cáo" }));
    await waitFor(() =>
      expect(post).toHaveBeenCalledWith("/api/reports", {
        body: { targetType: 1, targetId: 90, reportReasonTemplateId: 6, data: undefined },
      }),
    );
  });
  it("keeps the note and displays a duplicate-report error", async () => {
    vi.spyOn(api, "GET").mockResolvedValue({ data: [], response: new Response() } as never);
    vi.spyOn(api, "POST").mockRejectedValue(new ApiError(409, "Bạn đã báo cáo đối tượng này."));
    const user = userEvent.setup();
    mount(<ReportForm targetType={1} targetId={90} />);
    await user.type(screen.getByLabelText("Mô tả báo cáo"), "Giữ nội dung");
    await user.click(screen.getByRole("button", { name: "Gửi báo cáo" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Bạn đã báo cáo");
    expect(screen.getByLabelText("Mô tả báo cáo")).toHaveValue("Giữ nội dung");
  });
  it("requires confirmation and invalidates comment evidence after accepting a report", async () => {
    const post = vi.spyOn(api, "POST").mockResolvedValue({ response: new Response(null, { status: 204 }) } as never);
    const user = userEvent.setup();
    const cache = mount(<ReportResolution report={report} />);
    const invalidate = vi.spyOn(cache, "invalidateQueries");
    await user.type(screen.getByLabelText("Ghi chú xử lý"), " Đã kiểm tra ");
    await user.click(screen.getByRole("button", { name: "Chấp nhận báo cáo" }));
    expect(post).not.toHaveBeenCalled();
    await user.click(screen.getByRole("button", { name: "Xác nhận chấp nhận" }));
    await waitFor(() =>
      expect(post).toHaveBeenCalledWith("/api/reports/{reportId}/accept", {
        params: { path: { reportId: 17 } },
        body: { note: "Đã kiểm tra" },
      }),
    );
    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: ["moderation"] }));
  });
  it("does not offer resolution again on a completed report", () => {
    mount(
      <ReportResolution
        report={{
          ...report,
          status: 4,
          resolutionNote: "Đã ẩn",
          resolvedAt: "2026-11-04T10:00:00Z",
          resolvedByUserId: 3,
          resolvedByUserName: "kiem_duyet",
        }}
      />,
    );
    expect(screen.queryByRole("button", { name: "Chấp nhận báo cáo" })).not.toBeInTheDocument();
    expect(screen.getByText("Đã ẩn")).toBeInTheDocument();
    expect(screen.getByText(/Nhân viên kiem_duyet/)).toBeInTheDocument();
  });
});
