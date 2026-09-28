import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import type { Series, Work } from "@/lib/types"

const actions = vi.hoisted(() => ({
  createSeries: vi.fn(),
  updateSeries: vi.fn(),
  setSeriesWorks: vi.fn(),
  reorderSeries: vi.fn(),
  deleteSeries: vi.fn(),
}))
vi.mock("@/lib/actions/works", () => actions)
vi.mock("next/navigation", () => ({ useRouter: () => ({ refresh: vi.fn() }) }))

import { SeriesManager } from "@/components/series-manager"

const work = (id: string, position: number): Work => ({
  id,
  ownerId: "me",
  shootingContext: `Work ${id}`,
  exhibited: true,
  galleryPosition: position,
  postCount: 0,
  currentVersion: {
    id: `v-${id}`,
    number: 1,
    masterId: `${id}-m`,
    thumbnailId: `${id}-t`,
    exif: { shutterSpeed: null, aperture: null, iso: null, focalLength: null, make: null, model: null, dateShot: null },
    note: null,
    createdAt: "2026-09-01T00:00:00Z",
  },
  versions: [],
  nextVersionNumber: 2,
  createdAt: "2026-09-01T00:00:00Z",
})

const series: Series = { id: "s1", name: "Waders", description: "Low tide", position: 1, workIds: ["a", "b"] }
const exhibited = [work("a", 1), work("b", 2), work("c", 3)]

describe("SeriesManager", () => {
  beforeEach(() => {
    Object.values(actions).forEach(a => a.mockReset().mockResolvedValue({ ok: true, value: undefined }))
  })

  it("shows Free Tier Members that Series are a Paid Tier feature, with no way to create one", () => {
    render(<SeriesManager series={[]} exhibited={exhibited} isPaidTier={false} />)

    expect(screen.getByText(/paid tier/i, { selector: "p" })).toBeInTheDocument()
    expect(screen.getByRole("link", { name: /upgrade to paid tier/i })).toHaveAttribute("href", "/account")
    expect(screen.queryByRole("button", { name: /create series/i })).not.toBeInTheDocument()
  })

  it("creates a Series for Paid Tier Members", () => {
    render(<SeriesManager series={[]} exhibited={exhibited} isPaidTier />)

    fireEvent.change(screen.getByLabelText("New Series name"), { target: { value: "Shorebirds" } })
    fireEvent.click(screen.getByRole("button", { name: /create series/i }))

    expect(actions.createSeries).toHaveBeenCalledWith("Shorebirds", "")
  })

  // Each change sends the Series' whole ordered list of Works.
  it.each([
    ["reorders", () => fireEvent.click(screen.getByRole("button", { name: "Move Work 1 later" })), ["b", "a"]],
    ["removes", () => fireEvent.click(screen.getByRole("button", { name: "Remove Work 2 from Waders" })), ["a"]],
    ["adds", () => fireEvent.change(screen.getByRole("combobox"), { target: { value: "c" } }), ["a", "b", "c"]],
  ])("%s Works", (_, act, expected) => {
    render(<SeriesManager series={[series]} exhibited={exhibited} isPaidTier />)

    act()

    expect(actions.setSeriesWorks).toHaveBeenCalledWith("s1", expected)
  })

  it("lets a lapsed Member delete but not edit their Series", () => {
    render(<SeriesManager series={[series]} exhibited={exhibited} isPaidTier={false} />)

    expect(screen.queryByRole("button", { name: "Edit" })).not.toBeInTheDocument()
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole("button", { name: "Delete" }))
    expect(actions.deleteSeries).toHaveBeenCalledWith("s1")
  })
})
