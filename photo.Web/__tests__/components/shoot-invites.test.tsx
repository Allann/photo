import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import type { ShootInvite } from "@/lib/types"

const hooks = vi.hoisted(() => ({
  invites: [] as ShootInvite[],
  actions: {
    make: { mutate: vi.fn(), mutateAsync: vi.fn().mockResolvedValue({}), isPending: false },
    answer: { mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false },
  },
}))
vi.mock("@/lib/api/shoot-invites", () => ({
  useShootInvites: () => ({ data: hooks.invites }),
  useShootInviteActions: () => hooks.actions,
}))

import { ShootInvites } from "@/components/shoot-invites"

const invite: ShootInvite = {
  inviteId: "s1",
  groupId: "g1",
  where: "Mt Coot-tha lookout",
  on: "2030-01-05",
  note: "Blue hour",
  hostId: "h",
  hostAlias: "jess",
  coming: ["sam"],
  amComing: null,
}

describe("ShootInvites", () => {
  beforeEach(() => {
    hooks.invites = [invite]
    hooks.actions.answer.mutate.mockReset()
    hooks.actions.make.mutateAsync.mockClear()
  })

  it("shows who is coming and lets a Member answer", () => {
    render(<ShootInvites groupId="g1" accessToken="t" isMember />)

    expect(screen.getByText("Coming: sam")).toBeInTheDocument()
    fireEvent.click(screen.getByRole("button", { name: "Yes" }))

    expect(hooks.actions.answer.mutate).toHaveBeenCalledWith({ inviteId: "s1", coming: true })
  })

  it("lets any Member suggest a shoot", () => {
    render(<ShootInvites groupId="g1" accessToken="t" isMember />)

    fireEvent.change(screen.getByLabelText("Where"), { target: { value: "Kangaroo Point cliffs" } })
    fireEvent.change(screen.getByLabelText("Day"), { target: { value: "2030-02-01" } })
    fireEvent.click(screen.getByRole("button", { name: /suggest a shoot/i }))

    expect(hooks.actions.make.mutateAsync).toHaveBeenCalledWith({ where: "Kangaroo Point cliffs", on: "2030-02-01", note: "" })
  })

  it("shows guests the invites without answer buttons", () => {
    render(<ShootInvites groupId="g1" isMember={false} />)

    expect(screen.getByText(/Mt Coot-tha lookout/)).toBeInTheDocument()
    expect(screen.queryByRole("button", { name: "Yes" })).not.toBeInTheDocument()
    expect(screen.queryByRole("form", { name: /suggest a shoot/i })).not.toBeInTheDocument()
  })
})
