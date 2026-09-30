import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import type { Group } from "@/lib/types"

const join = vi.hoisted(() => ({ mutate: vi.fn(), isPending: false, isError: false }))
vi.mock("@/lib/api/groups", () => ({ useMembership: () => ({ join }) }))

import { GroupCard } from "@/components/group-card"

const group: Group = {
  id: "g1",
  name: "Coastal Light",
  status: "Active",
  memberCount: 4,
  taxonomyPath: "Coastal",
  taxonomyNodeIds: ["n1"],
  isMember: false,
}

describe("GroupCard", () => {
  beforeEach(() => join.mutate.mockReset())

  it("lets a signed-in non-member join from the card", () => {
    render(<GroupCard group={group} accessToken="t" />)

    fireEvent.click(screen.getByRole("button", { name: "Join Coastal Light" }))

    expect(join.mutate).toHaveBeenCalled()
  })

  it("shows Joined for a member", () => {
    render(<GroupCard group={{ ...group, isMember: true }} accessToken="t" />)

    expect(screen.getByText("Joined")).toBeInTheDocument()
    expect(screen.queryByRole("button")).not.toBeInTheDocument()
  })

  it("offers no Join to guests or on Archived Groups", () => {
    const { rerender } = render(<GroupCard group={group} />)
    expect(screen.queryByRole("button")).not.toBeInTheDocument()

    rerender(<GroupCard group={{ ...group, status: "Archived" }} accessToken="t" />)
    expect(screen.queryByRole("button")).not.toBeInTheDocument()
  })
})
