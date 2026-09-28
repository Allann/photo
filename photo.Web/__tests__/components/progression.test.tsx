import { render, screen, fireEvent, within } from "@testing-library/react"
import { describe, it, expect } from "vitest"
import { CompareView } from "@/components/compare-view"
import { ProgressionPanel } from "@/components/progression-panel"
import { compareTargets } from "@/lib/follow-up"
import type { FollowUpEntry, FollowUpThread } from "@/lib/types"

const scores = (exposure: number) => [
  { criterion: "exposure", label: "Exposure", type: "technical" as const, mean: exposure, count: 1 },
]

const entry = (n: number, overrides: Partial<FollowUpEntry> = {}): FollowUpEntry => ({
  postId: `p${n}`,
  versionNumber: n,
  postedAt: `2026-10-0${n}T00:00:00Z`,
  removed: false,
  canOpen: true,
  critiquedByViewer: false,
  thumbnailId: `t${n}`,
  masterId: `m${n}`,
  versionNote: n === 1 ? null : `Edit ${n}`,
  critiqueCount: 1,
  scores: scores(n * 2),
  ...overrides,
})

const removed = (n: number): FollowUpEntry =>
  entry(n, { postId: null, removed: true, canOpen: false, thumbnailId: null, masterId: null, scores: null })

const paidThread: FollowUpThread = { latestPostId: "p3", seesProgression: true, posts: [entry(1), entry(2), entry(3)] }

describe("ProgressionPanel", () => {
  it("is never shown to viewers without the progression (Free Tier and guests)", () => {
    const { container } = render(
      <ProgressionPanel thread={{ ...paidThread, seesProgression: false }} currentPostId="p3" />
    )
    expect(container).toBeEmptyDOMElement()
  })

  it("shows a filmstrip of every Post, highlighting the current one and marking removed Versions", () => {
    render(<ProgressionPanel thread={{ ...paidThread, posts: [removed(1), entry(2), entry(3)] }} currentPostId="p2" />)

    const strip = screen.getByRole("navigation", { name: /versions in this group/i })
    expect(within(strip).getByText("v1 removed by owner")).toBeInTheDocument()
    expect(within(strip).getByRole("link", { current: "page" })).toHaveAttribute("href", "/post/p2")
    expect(within(strip).getByRole("link", { name: /v3 · latest/ })).toHaveAttribute("href", "/post/p3")
  })

  it("shows score changes since the previous Post", () => {
    render(<ProgressionPanel thread={paidThread} currentPostId="p3" />)

    const panel = screen.getByRole("region", { name: /score changes/i })
    expect(panel).toHaveTextContent("Since v2")
    expect(panel).toHaveTextContent("Exposure 4.0 → 6.0 (+2.0)")
  })

  it("expands and collapses the timeline inside the score panel", () => {
    render(<ProgressionPanel thread={paidThread} currentPostId="p3" />)
    const toggle = screen.getByRole("button", { name: /show timeline/i })

    fireEvent.click(toggle)
    const timeline = screen.getByRole("list", { name: /timeline/i })
    expect(within(timeline).getByText("Original Post")).toBeInTheDocument()
    expect(within(timeline).getByText("Edit 3")).toBeInTheDocument()

    fireEvent.click(screen.getByRole("button", { name: /hide timeline/i }))
    expect(screen.queryByRole("list", { name: /timeline/i })).not.toBeInTheDocument()
  })
})

describe("compareTargets", () => {
  it("appears only on the latest Post", () => {
    expect(compareTargets(paidThread, "p2")).toBeNull()
    expect(compareTargets(paidThread, "p3")).not.toBeNull()
  })

  it("defaults to the previous Version and offers the initial one", () => {
    const targets = compareTargets(paidThread, "p3")!
    expect(targets.previous.versionNumber).toBe(2)
    expect(targets.initial.versionNumber).toBe(1)
    expect(targets.sameVersion).toBe(false)
  })

  it("skips removed Versions, so Initial is the earliest surviving one", () => {
    const targets = compareTargets({ ...paidThread, posts: [removed(1), entry(2), entry(3)] }, "p3")!
    expect(targets.initial.versionNumber).toBe(2)
    expect(targets.sameVersion).toBe(true)
  })

  it("is unavailable when no earlier Version survives", () => {
    expect(compareTargets({ ...paidThread, posts: [removed(1), entry(3)] }, "p3")).toBeNull()
  })
})

describe("CompareView", () => {
  it("compares against Previous by default and switches to Initial", () => {
    const { previous, initial, sameVersion } = compareTargets(paidThread, "p3")!
    render(<CompareView current={entry(3)} previous={previous} initial={initial} sameVersion={sameVersion} />)

    expect(screen.getByRole("button", { name: "Previous (v2)" })).toHaveAttribute("aria-pressed", "true")
    expect(screen.getByAltText("Version 2")).toBeInTheDocument()

    fireEvent.click(screen.getByRole("button", { name: "Initial (v1)" }))
    expect(screen.getByAltText("Version 1")).toBeInTheDocument()
  })

  it("disables Initial when it is the same Version as Previous", () => {
    render(<CompareView current={entry(3)} previous={entry(2)} initial={entry(2)} sameVersion />)

    expect(screen.getByRole("button", { name: "Initial (v2)" })).toBeDisabled()
  })
})
