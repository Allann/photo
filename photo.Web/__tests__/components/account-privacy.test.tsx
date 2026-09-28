import { render, screen, fireEvent, waitFor } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"

const actions = vi.hoisted(() => ({ deleteAccount: vi.fn(), requestDataExport: vi.fn() }))
const auth = vi.hoisted(() => ({ signOut: vi.fn() }))
vi.mock("@/lib/actions/works", () => actions)
vi.mock("next-auth/react", () => auth)
vi.mock("next/navigation", () => ({ useRouter: () => ({ refresh: vi.fn() }) }))

import { DataExportPanel, DeleteAccountPanel } from "@/components/account-privacy"

describe("DeleteAccountPanel", () => {
  beforeEach(() => {
    actions.deleteAccount.mockReset().mockResolvedValue({ ok: true, value: undefined })
    auth.signOut.mockReset()
  })

  it("only deletes once the alias is typed, then signs out", async () => {
    render(<DeleteAccountPanel alias="jess.m" />)
    fireEvent.click(screen.getByRole("button", { name: /delete my account/i }))
    const confirm = screen.getByRole("button", { name: /permanently delete/i })
    expect(confirm).toBeDisabled()

    fireEvent.change(screen.getByLabelText(/type your alias/i), { target: { value: "jess.m" } })
    fireEvent.click(confirm)

    await waitFor(() => expect(auth.signOut).toHaveBeenCalled())
    expect(actions.deleteAccount).toHaveBeenCalledWith(false)
  })

  it("can keep Posts anonymised", async () => {
    render(<DeleteAccountPanel alias="jess.m" />)
    fireEvent.click(screen.getByRole("button", { name: /delete my account/i }))
    fireEvent.click(screen.getByRole("checkbox"))
    fireEvent.change(screen.getByLabelText(/type your alias/i), { target: { value: "jess.m" } })
    fireEvent.click(screen.getByRole("button", { name: /permanently delete/i }))

    await waitFor(() => expect(actions.deleteAccount).toHaveBeenCalledWith(true))
  })
})

describe("DataExportPanel", () => {
  it("offers the download once the export is ready", () => {
    render(<DataExportPanel latest={{ id: "x", status: "ready", requestedAt: "2026-09-28T00:00:00Z", readyAt: "2026-09-28T00:00:05Z", downloadUrl: "/members/me/data-export/file" }} />)

    expect(screen.getByRole("link", { name: /download your data/i })).toHaveAttribute("href", "/account/data-export")
  })

  it("says it is preparing while pending", () => {
    render(<DataExportPanel latest={{ id: "x", status: "pending", requestedAt: "2026-09-28T00:00:00Z", readyAt: null, downloadUrl: null }} />)

    expect(screen.getByText(/preparing your export/i)).toBeInTheDocument()
  })
})
