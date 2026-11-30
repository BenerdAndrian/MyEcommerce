import { render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DemoAccounts } from "./demo-accounts";

describe("DemoAccounts", () => {
  afterEach(() => vi.unstubAllEnvs());

  it("shows the configured demo accounts in demo mode", () => {
    vi.stubEnv("NEXT_PUBLIC_DEMO_MODE", "true");
    vi.stubEnv("NEXT_PUBLIC_DEMO_CUSTOMER", "minh / demo-pass");
    vi.stubEnv("NEXT_PUBLIC_DEMO_ADMIN", "admin / admin-pass");

    render(<DemoAccounts />);

    expect(screen.getByText("Tài khoản demo")).toBeInTheDocument();
    expect(screen.getByText("minh / demo-pass")).toBeInTheDocument();
    expect(screen.getByText("admin / admin-pass")).toBeInTheDocument();
  });

  it("lists only the accounts that are set", () => {
    vi.stubEnv("NEXT_PUBLIC_DEMO_MODE", "true");
    vi.stubEnv("NEXT_PUBLIC_DEMO_CUSTOMER", "minh / demo-pass");
    vi.stubEnv("NEXT_PUBLIC_DEMO_ADMIN", "");

    render(<DemoAccounts />);

    expect(screen.getByText("minh / demo-pass")).toBeInTheDocument();
    expect(screen.queryByText(/Quản trị/)).not.toBeInTheDocument();
  });

  it("renders nothing outside demo mode", () => {
    vi.stubEnv("NEXT_PUBLIC_DEMO_MODE", "false");
    vi.stubEnv("NEXT_PUBLIC_DEMO_CUSTOMER", "minh / demo-pass");

    const { container } = render(<DemoAccounts />);

    expect(container).toBeEmptyDOMElement();
  });
});
