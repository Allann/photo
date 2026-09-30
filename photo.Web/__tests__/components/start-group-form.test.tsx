import { render, screen, fireEvent, waitFor } from "@testing-library/react"
import { beforeEach, describe, expect, it, vi } from "vitest"

const nav = vi.hoisted(() => ({ push: vi.fn() }))
const actions = vi.hoisted(() => ({ startGroup: vi.fn() }))
vi.mock("next/navigation", () => ({ useRouter: () => nav }))
vi.mock("@/lib/actions/groups", () => actions)

import { StartGroupForm } from "@/components/start-group-form"

const nodes = [
  { id: "n1", name: "Landscape", label: "Landscape", depth: 0 },
  { id: "n2", name: "Coastal", label: "Landscape › Coastal", depth: 1 },
]

beforeEach(() => {
  nav.push.mockReset()
  actions.startGroup.mockReset()
})

describe("StartGroupForm", () => {
  it("starts the Group under the preselected node and opens it", async () => {
    actions.startGroup.mockResolvedValue({ ok: true, value: { id: "g9" } })
    render(<StartGroupForm nodes={nodes} initialNodeId="n2" />)

    expect(screen.getByLabelText("Coastal")).toBeChecked()
    fireEvent.change(screen.getByLabelText("Group name"), { target: { value: "Dawn Patrol" } })
    fireEvent.click(screen.getByRole("button", { name: "Start Group" }))

    await waitFor(() => expect(actions.startGroup).toHaveBeenCalledWith("Dawn Patrol", ["n2"]))
    expect(nav.push).toHaveBeenCalledWith("/groups/g9")
  })

  it("shows why the API refused", async () => {
    actions.startGroup.mockResolvedValue({ ok: false, error: "Starting a Group is a Paid Tier feature." })
    render(<StartGroupForm nodes={nodes} />)

    fireEvent.change(screen.getByLabelText("Group name"), { target: { value: "Dawn Patrol" } })
    fireEvent.click(screen.getByLabelText("Landscape"))
    fireEvent.click(screen.getByRole("button", { name: "Start Group" }))

    expect(await screen.findByRole("alert")).toHaveTextContent("Paid Tier feature")
    expect(nav.push).not.toHaveBeenCalled()
  })
})
