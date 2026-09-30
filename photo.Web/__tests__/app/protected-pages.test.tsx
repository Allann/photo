import { render, screen } from "@testing-library/react"
import { beforeEach, describe, expect, it, vi } from "vitest"
import type { LapseStatus, MemberProfile, Report, Work } from "@/lib/types"

// Server Components are async functions: await them, then render the element they return.
const api = vi.hoisted(() => ({ responses: {} as Record<string, unknown> }))
vi.mock("@/lib/api/server", () => ({ serverApi: vi.fn(async (path: string) => api.responses[path] ?? null) }))
vi.mock("@/lib/require-session", () => ({ requireSession: vi.fn(async () => ({})) }))
vi.mock("next/navigation", () => ({
  redirect: (url: string) => { throw new Error(`REDIRECT ${url}`) },
  notFound: () => { throw new Error("NOT_FOUND") },
}))
vi.mock("@/components/layout/auth-header", () => ({ AuthHeader: () => null }))
vi.mock("@/components/work-card", () => ({ WorkCard: ({ children }: { children: React.ReactNode }) => <div>{children}</div> }))
vi.mock("@/components/exhibit-toggle", () => ({
  ExhibitToggle: ({ work, limitReached }: { work: Work; limitReached: boolean }) =>
    <span data-testid={`toggle-${work.id}`}>{limitReached ? "limit reached" : "can exhibit"}</span>,
}))
vi.mock("@/components/post-work-panel", () => ({ PostWorkPanel: () => null }))
vi.mock("@/components/gallery-order", () => ({ GalleryOrder: () => null }))
vi.mock("@/components/lapse-notice", () => ({ LapseNotice: () => <p>lapse notice</p> }))
vi.mock("@/components/series-manager", () => ({
  SeriesManager: ({ isPaidTier, hidden }: { isPaidTier: boolean; hidden: boolean }) =>
    <p data-testid="series">{`paid=${isPaidTier} hidden=${hidden}`}</p>,
}))
vi.mock("@/components/account-privacy", () => ({ DataExportPanel: () => null, DeleteAccountPanel: () => null }))
vi.mock("@/components/paid-tier-request", () => ({ PaidTierRequest: () => <p>paid tier request</p> }))
vi.mock("@/components/moderation", () => ({ ResolveReportButton: () => null }))

import StudioPage from "@/app/studio/page"
import AccountPage from "@/app/account/page"
import GroupReportsPage from "@/app/groups/[id]/reports/page"

const me = (over: Partial<MemberProfile> = {}): MemberProfile => ({
  id: "m1", email: "m@test", alias: "Marlow", editingSoftwarePreference: null,
  tier: "Free", paidTierSince: null, paidTierEndedAt: null, exhibitLimit: 10, ...over,
})

const work = (id: string, exhibited: boolean): Work => ({
  id, ownerId: "m1", shootingContext: null, exhibited, galleryPosition: null, postCount: 0,
  currentVersion: {
    id: `v-${id}`, number: 1, masterId: "m", thumbnailId: "t",
    exif: { shutterSpeed: null, aperture: null, iso: null, focalLength: null, make: null, model: null, dateShot: null },
    note: null, createdAt: "2026-09-01T00:00:00Z",
  },
  versions: [], nextVersionNumber: 2, createdAt: "2026-09-01T00:00:00Z",
})

const lapsed: LapseStatus = { state: "lapsed", graceEndsAt: null, keptWorkIds: [], suspendedWorkCount: 2, canRestore: false, keepLimit: 10 }

const report = (id: string, target: Report["target"]): Report => ({
  id, groupId: "g1", target, postId: "p1", critiqueId: null, reporterId: "r", reporterAlias: "Oskar",
  reason: "Off topic", reportedAt: "2026-09-20T00:00:00Z", open: true, resolvedAt: null, resolutionNote: null,
})

beforeEach(() => { api.responses = {} })

describe("StudioPage", () => {
  it("sends a Member whose session the API refuses to sign in, returning to the Studio", async () => {
    await expect(StudioPage()).rejects.toThrow("REDIRECT /signin?callbackUrl=%2Fstudio")
  })

  it("invites a first Share when there are no Works", async () => {
    api.responses = { "/works/mine": [], "/members/me": me() }

    render(await StudioPage())

    expect(screen.getByText(/0 Works/)).toBeInTheDocument()
    expect(screen.getByText(/No Works yet/)).toBeInTheDocument()
    expect(screen.getByTestId("exhibit-counter")).toHaveTextContent("0 of 10 Exhibits used")
    expect(screen.getByRole("link", { name: /View your Member Gallery/ })).toHaveAttribute("href", "/gallery/m1")
  })

  it("counts Exhibits against the Free Tier limit and blocks another once it is reached", async () => {
    api.responses = { "/works/mine": [work("a", true), work("b", false)], "/members/me": me({ exhibitLimit: 1 }) }

    render(await StudioPage())

    expect(screen.getByText(/2 Works/)).toBeInTheDocument()
    expect(screen.getByTestId("exhibit-counter")).toHaveTextContent("1 of 1 Exhibits used")
    expect(screen.getByTestId("toggle-b")).toHaveTextContent("limit reached")
    expect(screen.getByTestId("series")).toHaveTextContent("paid=false hidden=false")
  })

  it("shows no counter on the Paid Tier and a single Work in the singular", async () => {
    api.responses = { "/works/mine": [work("a", true)], "/members/me": me({ tier: "Paid", exhibitLimit: null }) }

    render(await StudioPage())

    expect(screen.getByText(/1 Work ·/)).toBeInTheDocument()
    expect(screen.queryByTestId("exhibit-counter")).not.toBeInTheDocument()
    expect(screen.getByTestId("toggle-a")).toHaveTextContent("can exhibit")
    expect(screen.getByTestId("series")).toHaveTextContent("paid=true hidden=false")
  })

  it("after a Paid Tier lapse, shows the notice and hides Series", async () => {
    api.responses = { "/works/mine": [work("a", true)], "/members/me/gallery/lapse": lapsed }

    render(await StudioPage())

    expect(screen.getByText("lapse notice")).toBeInTheDocument()
    expect(screen.getByTestId("series")).toHaveTextContent("hidden=true")
    expect(screen.queryByRole("link", { name: /View your Member Gallery/ })).not.toBeInTheDocument()
  })
})

describe("AccountPage", () => {
  it("sends a Member whose session the API refuses to sign in, returning to Account", async () => {
    await expect(AccountPage()).rejects.toThrow("REDIRECT /signin?callbackUrl=%2Faccount")
  })

  it("shows a Paid Tier Member when their Paid Tier began", async () => {
    api.responses = { "/members/me": me({ tier: "Paid", paidTierSince: "2026-08-15T00:00:00Z" }) }

    render(await AccountPage())

    expect(screen.getByTestId("member-tier")).toHaveTextContent("Paid Tier · since 15 August 2026")
    expect(screen.queryByText("paid tier request")).not.toBeInTheDocument()
  })

  it("shows a Free Tier Member when a previous Paid Tier ended", async () => {
    api.responses = { "/members/me": me({ paidTierEndedAt: "2026-09-01T00:00:00Z" }) }

    render(await AccountPage())

    expect(screen.getByTestId("member-tier")).toHaveTextContent("Free Tier · Paid Tier ended 1 September 2026")
    expect(screen.getByText("paid tier request")).toBeInTheDocument()
  })

  it("shows a plain Free Tier Member", async () => {
    api.responses = { "/members/me": me() }

    render(await AccountPage())

    expect(screen.getByTestId("member-tier")).toHaveTextContent(/^Free Tier$/)
    expect(screen.getByText("Marlow")).toBeInTheDocument()
  })
})

describe("GroupReportsPage", () => {
  const page = () => GroupReportsPage({ params: Promise.resolve({ id: "g1" }) })
  const group = { id: "g1", name: "Coastal Light" }

  it("is not found for someone who may not moderate the Group", async () => {
    api.responses = { "/groups/g1": group }

    await expect(page()).rejects.toThrow("NOT_FOUND")
  })

  it("says so when nothing is waiting", async () => {
    api.responses = { "/groups/g1": group, "/admin/groups/g1/reports": [] }

    render(await page())

    expect(screen.getByText("Nothing waiting.")).toBeInTheDocument()
    expect(screen.getByRole("link", { name: "← Coastal Light" })).toHaveAttribute("href", "/groups/g1")
  })

  it("lists open Reports, naming Critique Reports as such", async () => {
    api.responses = { "/groups/g1": group, "/admin/groups/g1/reports": [report("r1", "post"), report("r2", "critique")] }

    render(await page())

    expect(screen.getByText("2 open Reports")).toBeInTheDocument()
    expect(screen.getByText(/A Critique on/)).toBeInTheDocument()
  })

  it("uses the singular for one Report", async () => {
    api.responses = { "/groups/g1": group, "/admin/groups/g1/reports": [report("r1", "post")] }

    render(await page())

    expect(screen.getByText("1 open Report")).toBeInTheDocument()
  })
})
