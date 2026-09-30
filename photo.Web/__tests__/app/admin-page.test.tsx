import { render, screen } from "@testing-library/react"
import { beforeEach, describe, expect, it, vi } from "vitest"
import type { AdminGroup, TaxonomyNode } from "@/lib/types"

const api = vi.hoisted(() => ({ responses: {} as Record<string, unknown>, session: {} as { isSiteAdmin?: boolean } }))
vi.mock("@/lib/api/server", () => ({ serverApi: vi.fn(async (path: string) => api.responses[path] ?? null) }))
vi.mock("@/lib/require-session", () => ({ requireSession: vi.fn(async () => api.session) }))
vi.mock("next/navigation", () => ({
  notFound: () => { throw new Error("NOT_FOUND") },
  useRouter: () => ({ refresh: vi.fn() }),
}))
vi.mock("@/components/layout/auth-header", () => ({ AuthHeader: () => null }))
vi.mock("@/lib/actions/admin", () => ({}))

import AdminPage from "@/app/admin/page"

const tree: TaxonomyNode[] = [
  { id: "n1", name: "Landscape", slug: "landscape", path: "/landscape", parentId: null,
    children: [{ id: "n2", name: "Coastal", slug: "coastal", path: "/landscape/coastal", parentId: "n1", children: [] }] },
]
const group = (over: Partial<AdminGroup> = {}): AdminGroup => ({
  id: "g1", name: "Coastal Light", status: "Active", memberCount: 5, memberThreshold: 2,
  belowThresholdSince: null, dormantSince: null, admins: [], hasGroupAdmin: false, taxonomyNodeIds: ["n2"], ...over,
})

beforeEach(() => {
  api.session = { isSiteAdmin: true }
  api.responses = { "/admin/groups": [group(), group({ id: "g2", name: "Quiet Ones", status: "Dormant", dormantSince: "2026-06-01" })], "/taxonomy/": tree }
})

describe("AdminPage", () => {
  it("is a 404 for anyone without the Site Admin role", async () => {
    api.session = { isSiteAdmin: false }
    await expect(AdminPage()).rejects.toThrow("NOT_FOUND")
  })

  it("is a 404 when the API refuses the admin calls", async () => {
    api.responses = {}
    await expect(AdminPage()).rejects.toThrow("NOT_FOUND")
  })

  it("lists the Groups and offers Archive only on Dormant ones", async () => {
    render(await AdminPage())

    expect(screen.getByText("Coastal Light")).toBeInTheDocument()
    expect(screen.getByText("Quiet Ones")).toBeInTheDocument()
    expect(screen.getAllByRole("button", { name: "Archive…" })).toHaveLength(1)
    expect(screen.getByRole("option", { name: "Landscape › Coastal" })).toBeInTheDocument()
    expect(screen.getByText("No pending proposals.")).toBeInTheDocument()
  })
})
