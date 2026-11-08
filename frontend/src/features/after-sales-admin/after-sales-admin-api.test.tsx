import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ADMIN_REFUNDS_KEY } from "@/features/refunds-admin/refunds-api";
import { api } from "@/lib/api/client";
import { useAdminAfterSaleAction } from "./after-sales-admin-api";

afterEach(() => vi.restoreAllMocks());

describe("useAdminAfterSaleAction", () => {
  it("refreshes the refund lists after a passed inspection, which creates the refund on the backend", async () => {
    vi.spyOn(api, "POST").mockResolvedValue({ data: {}, response: new Response() } as never);
    const client = new QueryClient({ defaultOptions: { mutations: { retry: false } } });
    const invalidate = vi.spyOn(client, "invalidateQueries");
    const { result } = renderHook(() => useAdminAfterSaleAction(4015), {
      wrapper: ({ children }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>,
    });

    result.current.mutate({ kind: "inspectApprove", note: null });

    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ADMIN_REFUNDS_KEY });
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ["admin-after-sales"] });
  });
});
