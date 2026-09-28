import { render, screen, fireEvent, waitFor } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"

const actions = vi.hoisted(() => ({
  report: vi.fn(),
  setPinned: vi.fn(),
  removePostFromGroup: vi.fn(),
  removeCritique: vi.fn(),
  resolveReport: vi.fn(),
}))
const router = vi.hoisted(() => ({ refresh: vi.fn(), push: vi.fn() }))
vi.mock("@/lib/actions/works", () => actions)
vi.mock("next/navigation", () => ({ useRouter: () => router }))

import { ModeratePost, ReportButton } from "@/components/moderation"

describe("ReportButton", () => {
  beforeEach(() => actions.report.mockReset().mockResolvedValue({ ok: true, value: undefined }))

  it("asks for a reason before sending, then thanks the reporter", async () => {
    render(<ReportButton target={{ postId: "p1" }} label="Report this Post" />)

    fireEvent.click(screen.getByRole("button", { name: "Report this Post" }))
    const send = screen.getByRole("button", { name: /send report/i })
    expect(send).toBeDisabled()

    fireEvent.change(screen.getByLabelText(/why are you reporting/i), { target: { value: "Stolen photo" } })
    fireEvent.click(send)

    expect(await screen.findByText(/reported/i)).toBeInTheDocument()
    expect(actions.report).toHaveBeenCalledWith({ postId: "p1" }, "Stolen photo")
  })

  it("shows why a report failed", async () => {
    actions.report.mockResolvedValue({ ok: false, error: "You have already reported this Critique." })
    render(<ReportButton target={{ critiqueId: "c1" }} />)

    fireEvent.click(screen.getByRole("button", { name: "Report" }))
    fireEvent.change(screen.getByLabelText(/why are you reporting/i), { target: { value: "Abusive" } })
    fireEvent.click(screen.getByRole("button", { name: /send report/i }))

    expect(await screen.findByText("You have already reported this Critique.")).toBeInTheDocument()
  })
})

describe("ModeratePost", () => {
  beforeEach(() => {
    Object.values(actions).forEach(a => a.mockReset().mockResolvedValue({ ok: true, value: undefined }))
    router.push.mockReset()
  })

  it("pins an unpinned Post", () => {
    render(<ModeratePost groupId="g1" postId="p1" pinned={false} />)

    fireEvent.click(screen.getByRole("button", { name: /pin to top of group/i }))

    expect(actions.setPinned).toHaveBeenCalledWith("g1", "p1", true)
  })

  it("confirms before removing a Post, then returns to the Group", async () => {
    render(<ModeratePost groupId="g1" postId="p1" pinned />)

    fireEvent.click(screen.getByRole("button", { name: /remove post from group/i }))
    expect(actions.removePostFromGroup).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole("button", { name: /confirm removal/i }))

    await waitFor(() => expect(router.push).toHaveBeenCalledWith("/groups/g1"))
    expect(actions.removePostFromGroup).toHaveBeenCalledWith("g1", "p1")
  })
})
