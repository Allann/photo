import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import type { GroupEvent } from "@/lib/types"

const hooks = vi.hoisted(() => {
  const mutation = () => ({ mutate: vi.fn(), mutateAsync: vi.fn().mockResolvedValue({}), isPending: false })
  return {
    events: [] as GroupEvent[],
    actions: { create: mutation(), cancel: mutation(), rsvp: mutation() },
  }
})
vi.mock("@/lib/api/events", () => ({
  useGroupEvents: () => ({ data: hooks.events }),
  useEventActions: () => hooks.actions,
  useRsvpList: () => ({ data: { eventId: "e1", headcount: 1, rsvps: [{ memberId: "m", alias: "jess", answer: "attending", respondedAt: "" }] } }),
}))

import { GroupEvents } from "@/components/group-events"

const event: GroupEvent = {
  id: "e1",
  groupId: "g1",
  location: "Toorbul foreshore",
  startsAt: "2030-01-05T20:00:00Z",
  description: "Dawn shorebird walk",
  cancelled: false,
  attendingCount: 1,
  myRsvp: null,
}

describe("GroupEvents", () => {
  beforeEach(() => {
    hooks.events = [event]
    Object.values(hooks.actions).forEach(a => a.mutate.mockReset())
  })

  it("lets a Member RSVP, without Group Admin controls", () => {
    render(<GroupEvents groupId="g1" accessToken="t" isMember canModerate={false} />)

    fireEvent.click(screen.getByRole("button", { name: "Attending" }))

    expect(hooks.actions.rsvp.mutate).toHaveBeenCalledWith({ eventId: "e1", answer: "attending" })
    expect(screen.queryByRole("button", { name: /cancel event/i })).not.toBeInTheDocument()
    expect(screen.queryByRole("form", { name: /new event/i })).not.toBeInTheDocument()
  })

  it("gives the Group Admin create, cancel and the headcount", () => {
    render(<GroupEvents groupId="g1" accessToken="t" isMember canModerate />)

    fireEvent.click(screen.getByRole("button", { name: "RSVPs" }))
    expect(screen.getByText("Headcount: 1")).toBeInTheDocument()

    fireEvent.click(screen.getByRole("button", { name: /cancel event/i }))
    expect(hooks.actions.cancel.mutate).toHaveBeenCalledWith("e1")
    expect(screen.getByRole("form", { name: /new event/i })).toBeInTheDocument()
  })

  it("stays out of the way when there are no Events and the viewer cannot create one", () => {
    hooks.events = []
    const { container } = render(<GroupEvents groupId="g1" isMember={false} canModerate={false} />)

    expect(container).toBeEmptyDOMElement()
  })
})
