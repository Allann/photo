import { render, screen, fireEvent, waitFor } from "@testing-library/react"
import { beforeEach, describe, expect, it, vi } from "vitest"

const actions = vi.hoisted(() => ({
  createTaxonomyNode: vi.fn(),
  createGroup: vi.fn(),
  archiveGroup: vi.fn(),
  appointGroupAdmin: vi.fn(),
  dismissGroupAdmin: vi.fn(),
  groupMembers: vi.fn(),
  linkGroupToNode: vi.fn(),
  renameGroup: vi.fn(),
  reviewReparentProposal: vi.fn(),
  searchMembers: vi.fn(),
  setPaidTier: vi.fn(),
  setSiteAdmin: vi.fn(),
}))
vi.mock("@/lib/actions/admin", () => actions)
vi.mock("next/navigation", () => ({ useRouter: () => ({ refresh: vi.fn() }) }))

import { AddNodeForm, AdminGroupList, CreateGroupForm, PaidTierPanel, SiteAdminsPanel, slugify } from "@/components/admin-console"
import type { AdminGroup, AdminMember } from "@/lib/types"

const nodes = [
  { id: "n1", name: "Landscape", label: "Landscape", depth: 0 },
  { id: "n2", name: "Coastal", label: "Landscape › Coastal", depth: 1 },
]
const ok = { ok: true, value: undefined }

beforeEach(() => Object.values(actions).forEach(a => a.mockReset().mockResolvedValue(ok)))

describe("slugify", () => {
  it("makes a slug the API accepts", () => {
    expect(slugify("  Blue Mountains & Beyond! ")).toBe("blue-mountains-beyond")
  })
})

describe("AddNodeForm", () => {
  it("adds a child node with a slug derived from the name", async () => {
    render(<AddNodeForm nodes={nodes} />)
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Blue Mountains" } })
    fireEvent.change(screen.getByLabelText("Parent"), { target: { value: "n1" } })
    fireEvent.click(screen.getByRole("button", { name: "Add node" }))

    await waitFor(() => expect(actions.createTaxonomyNode).toHaveBeenCalledWith("Blue Mountains", "blue-mountains", "n1"))
  })

  it("shows the API's refusal", async () => {
    actions.createTaxonomyNode.mockResolvedValue({ ok: false, error: "Slug is already taken." })
    render(<AddNodeForm nodes={nodes} />)
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Coastal" } })
    fireEvent.click(screen.getByRole("button", { name: "Add node" }))

    expect(await screen.findByRole("alert")).toHaveTextContent("Slug is already taken.")
  })
})

describe("CreateGroupForm", () => {
  it("needs at least one node, then creates the Group linked to the chosen nodes", async () => {
    render(<CreateGroupForm nodes={nodes} />)
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Surf Shooters" } })
    const submit = screen.getByRole("button", { name: "Create Group" })
    expect(submit).toBeDisabled()

    fireEvent.click(screen.getByLabelText("Coastal"))
    fireEvent.click(submit)

    await waitFor(() => expect(actions.createGroup).toHaveBeenCalledWith("Surf Shooters", ["n2"], null))
  })
})

describe("AdminGroupList", () => {
  const dormant: AdminGroup = {
    id: "g1", name: "Quiet Ones", status: "Dormant", memberCount: 1, memberThreshold: 5, belowThresholdSince: null,
    dormantSince: "2026-06-01", admins: [{ memberId: "m1", alias: "Wren", appointedAt: "" }], hasGroupAdmin: true,
    taxonomyNodeIds: ["n1"],
  }

  it("renames a Group and links it to another node", async () => {
    render(<AdminGroupList groups={[dormant]} nodes={nodes} />)

    fireEvent.click(screen.getByRole("button", { name: "Rename…" }))
    fireEvent.change(screen.getByLabelText("New name for Quiet Ones"), { target: { value: "Quiet Coast" } })
    fireEvent.click(screen.getByRole("button", { name: "Save" }))
    await waitFor(() => expect(actions.renameGroup).toHaveBeenCalledWith("g1", "Quiet Coast"))

    fireEvent.click(screen.getByRole("button", { name: "+ Link…" }))
    expect(screen.queryByRole("option", { name: "Landscape" })).not.toBeInTheDocument()
    fireEvent.change(screen.getByLabelText("Node to link to Quiet Ones"), { target: { value: "n2" } })
    fireEvent.click(screen.getByRole("button", { name: "Link" }))
    await waitFor(() => expect(actions.linkGroupToNode).toHaveBeenCalledWith("g1", "n2"))
  })

  it("offers no changes on an Archived Group", () => {
    render(<AdminGroupList groups={[{ ...dormant, status: "Archived" }]} nodes={nodes} />)
    expect(screen.queryByRole("button", { name: "Rename…" })).not.toBeInTheDocument()
    expect(screen.queryByRole("button", { name: "+ Link…" })).not.toBeInTheDocument()
    expect(screen.queryByRole("button", { name: "Archive…" })).not.toBeInTheDocument()
  })

  it("archives a Dormant Group only after confirmation", async () => {
    render(<AdminGroupList groups={[dormant]} nodes={nodes} />)
    fireEvent.click(screen.getByRole("button", { name: "Archive…" }))
    fireEvent.click(screen.getByRole("button", { name: "Archive" }))

    await waitFor(() => expect(actions.archiveGroup).toHaveBeenCalledWith("g1"))
  })

  it("dismisses a Group Admin and appoints another Member", async () => {
    actions.groupMembers.mockResolvedValue({ ok: true, value: [
      { id: "m1", alias: "Wren", joinedAt: "" }, { id: "m2", alias: "Marlow", joinedAt: "" },
    ] })
    render(<AdminGroupList groups={[dormant]} nodes={nodes} />)

    fireEvent.click(screen.getByRole("button", { name: "Dismiss Wren as Group Admin of Quiet Ones" }))
    await waitFor(() => expect(actions.dismissGroupAdmin).toHaveBeenCalledWith("g1", "m1"))

    fireEvent.click(screen.getByRole("button", { name: "+ Appoint…" }))
    const select = await screen.findByLabelText("Member to appoint in Quiet Ones")
    expect(screen.queryByRole("option", { name: "Wren" })).not.toBeInTheDocument()
    fireEvent.change(select, { target: { value: "m2" } })
    fireEvent.click(screen.getByRole("button", { name: "Appoint" }))

    await waitFor(() => expect(actions.appointGroupAdmin).toHaveBeenCalledWith("g1", "m2"))
  })
})

describe("PaidTierPanel", () => {
  const juniper: AdminMember = {
    id: "m3", alias: "Juniper", email: "juniper@talovyn.test", tier: "Free", paidTierSince: null, paidTierRequestedAt: "2026-09-30T00:00:00Z",
  }

  it("lists open requests and grants the Paid Tier", async () => {
    render(<PaidTierPanel requests={[juniper]} />)

    expect(screen.getByText(/requested/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole("button", { name: "Grant the Paid Tier to Juniper" }))

    await waitFor(() => expect(actions.setPaidTier).toHaveBeenCalledWith("m3", true))
  })

  it("searches Members and can remove the Paid Tier", async () => {
    actions.searchMembers.mockResolvedValue({ ok: true, value: [{ ...juniper, id: "m2", alias: "Marlow", tier: "Paid", paidTierRequestedAt: null }] })
    render(<PaidTierPanel requests={[]} />)
    expect(screen.getByText("No open Paid Tier requests.")).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText("Search Members"), { target: { value: "marl" } })
    fireEvent.click(screen.getByRole("button", { name: "Search" }))
    fireEvent.click(await screen.findByRole("button", { name: "Remove the Paid Tier from Marlow" }))

    expect(actions.searchMembers).toHaveBeenCalledWith("marl")
    await waitFor(() => expect(actions.setPaidTier).toHaveBeenCalledWith("m2", false))
  })
})

describe("SiteAdminsPanel", () => {
  const wren = { id: "m1", alias: "Wren", email: "wren@talovyn.test" }

  it("never offers to revoke the last Site Admin", () => {
    render(<SiteAdminsPanel admins={[wren]} />)
    expect(screen.getByRole("button", { name: "Revoke Site Admin from Wren" })).toBeDisabled()
  })

  it("makes a found Member a Site Admin and revokes another", async () => {
    actions.searchMembers.mockResolvedValue({ ok: true, value: [
      { id: "m1", alias: "Wren", email: "", tier: "Paid", paidTierSince: null, paidTierRequestedAt: null },
      { id: "m2", alias: "Marlow", email: "", tier: "Paid", paidTierSince: null, paidTierRequestedAt: null },
    ] })
    render(<SiteAdminsPanel admins={[wren, { id: "m3", alias: "Oskar", email: "" }]} />)

    fireEvent.click(screen.getByRole("button", { name: "Revoke Site Admin from Oskar" }))
    await waitFor(() => expect(actions.setSiteAdmin).toHaveBeenCalledWith("m3", false))

    fireEvent.change(screen.getByLabelText("Find a Member to make Site Admin"), { target: { value: "ma" } })
    fireEvent.click(screen.getByRole("button", { name: "Find" }))
    fireEvent.click(await screen.findByRole("button", { name: "Make Marlow a Site Admin" }))
    expect(screen.queryByRole("button", { name: "Make Wren a Site Admin" })).not.toBeInTheDocument()
    await waitFor(() => expect(actions.setSiteAdmin).toHaveBeenCalledWith("m2", true))
  })
})
