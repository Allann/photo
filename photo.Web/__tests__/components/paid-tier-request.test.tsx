import { render, screen, fireEvent, waitFor } from "@testing-library/react"
import { beforeEach, describe, expect, it, vi } from "vitest"

const nav = vi.hoisted(() => ({ refresh: vi.fn() }))
const actions = vi.hoisted(() => ({ requestPaidTier: vi.fn() }))
vi.mock("next/navigation", () => ({ useRouter: () => nav }))
vi.mock("@/lib/actions/membership", () => actions)

import { PaidTierRequest } from "@/components/paid-tier-request"

beforeEach(() => {
  nav.refresh.mockReset()
  actions.requestPaidTier.mockReset()
})

describe("PaidTierRequest", () => {
  it("asks the Site Admin for the Paid Tier", async () => {
    actions.requestPaidTier.mockResolvedValue({ ok: true, value: {} })
    render(<PaidTierRequest requestedAt={null} />)

    fireEvent.click(screen.getByRole("button", { name: "Request Paid Tier" }))

    await waitFor(() => expect(actions.requestPaidTier).toHaveBeenCalled())
    expect(nav.refresh).toHaveBeenCalled()
  })

  it("shows an open request instead of the button", () => {
    render(<PaidTierRequest requestedAt="2026-09-30T00:00:00Z" />)

    expect(screen.getByTestId("paid-tier-requested")).toHaveTextContent("Requested on 30 September 2026")
    expect(screen.queryByRole("button")).not.toBeInTheDocument()
  })
})
