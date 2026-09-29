import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { FollowUpLinks } from "@/components/follow-up-links"
import type { FollowUpEntry, FollowUpThread } from "@/lib/types"

const entry = (n: number, overrides: Partial<FollowUpEntry> = {}): FollowUpEntry => ({
  postId: `p${n}`,
  versionNumber: n,
  postedAt: `2026-10-0${n}T00:00:00Z`,
  removed: false,
  canOpen: true,
  critiquedByViewer: false,
  thumbnailId: `t${n}`,
  masterId: `m${n}`,
  versionNote: null,
  critiqueCount: 0,
  scores: [],
  ...overrides,
})

const freeView: FollowUpThread = {
  latestPostId: "p3",
  seesProgression: false,
  posts: [entry(1, { canOpen: false, thumbnailId: null }), entry(2, { canOpen: false, thumbnailId: null }), entry(3)],
}


vi.mock("next/navigation", () => ({ usePathname: () => "/post/p3" }))

describe("FollowUpLinks", () => {
  it("renders nothing for a Post without Follow-ups", () => {
    const { container } = render(
      <FollowUpLinks thread={{ ...freeView, posts: [entry(3)] }} currentPostId="p3" ownerAlias="jess.m" viewerIsGuest={false} />
    )
    expect(container).toBeEmptyDOMElement()
  })

  it("locks Versions the viewer cannot open and prompts Free Tier Members to upgrade", () => {
    render(<FollowUpLinks thread={freeView} currentPostId="p3" ownerAlias="jess.m" viewerIsGuest={false} />)

    expect(screen.queryByRole("link", { name: /v1/ })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole("button", { name: "Version 1 (Paid Tier)" }))

    expect(screen.getByRole("dialog", { name: /see how this work progressed/i })).toHaveTextContent("Version 1 is one of 3")
    expect(screen.getByRole("link", { name: "Upgrade to Paid Tier" })).toHaveAttribute("href", "/account")
  })

  it("offers guests the join copy, returning them to the Post after sign-in", () => {
    render(<FollowUpLinks thread={freeView} currentPostId="p3" ownerAlias="jess.m" viewerIsGuest />)

    fireEvent.click(screen.getByRole("button", { name: "Version 2 (Paid Tier)" }))

    expect(screen.getByRole("link", { name: "Join and upgrade" })).toHaveAttribute("href", "/signin?callbackUrl=%2Fpost%2Fp3")
  })

  it("shows the critic banner linking to the latest Post", () => {
    const thread = { ...freeView, posts: [entry(1, { critiquedByViewer: true }), freeView.posts[1], entry(3)] }
    render(<FollowUpLinks thread={thread} currentPostId="p1" ownerAlias="jess.m" viewerIsGuest={false} />)

    expect(screen.getByText("You critiqued this version.")).toBeInTheDocument()
    expect(screen.getByRole("link", { name: "See how it turned out: v3 →" })).toHaveAttribute("href", "/post/p3")
  })

  it("shows removed Versions in place of a link", () => {
    const thread = { ...freeView, posts: [entry(1, { removed: true, postId: null, canOpen: false }), entry(3)] }
    render(<FollowUpLinks thread={thread} currentPostId="p3" ownerAlias="jess.m" viewerIsGuest={false} />)

    expect(screen.getByText("v1 (removed by owner)")).toBeInTheDocument()
  })

  it("links every Version for viewers who see the progression", () => {
    const thread = { latestPostId: "p2", seesProgression: true, posts: [entry(1), entry(2)] }
    render(<FollowUpLinks thread={thread} currentPostId="p2" ownerAlias="jess.m" viewerIsGuest={false} />)

    expect(screen.getByRole("link", { name: /v1/ })).toHaveAttribute("href", "/post/p1")
    expect(screen.queryByText(/you critiqued/i)).not.toBeInTheDocument()
  })
})
