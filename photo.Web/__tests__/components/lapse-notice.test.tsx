import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import type { LapseStatus, Work } from "@/lib/types"

const actions = vi.hoisted(() => ({ keepAfterLapse: vi.fn(), restorePreviousGallery: vi.fn() }))
vi.mock("@/lib/actions/works", () => actions)
vi.mock("next/navigation", () => ({ useRouter: () => ({ refresh: vi.fn() }) }))

import { LapseNotice } from "@/components/lapse-notice"

const work = (n: number): Work => ({
  id: `w${n}`,
  ownerId: "me",
  shootingContext: null,
  exhibited: true,
  galleryPosition: n,
  postCount: 0,
  currentVersion: {
    id: `v${n}`,
    number: 1,
    masterId: `m${n}`,
    thumbnailId: `t${n}`,
    exif: { shutterSpeed: null, aperture: null, iso: null, focalLength: null, make: null, model: null, dateShot: null },
    note: null,
    createdAt: "2026-09-01T00:00:00Z",
  },
  versions: [],
  nextVersionNumber: 2,
  createdAt: "2026-09-01T00:00:00Z",
})

const twelve = Array.from({ length: 12 }, (_, i) => work(i + 1))
const status = (overrides: Partial<LapseStatus>): LapseStatus => ({
  state: "none",
  graceEndsAt: null,
  keptWorkIds: [],
  suspendedWorkCount: 0,
  canRestore: false,
  keepLimit: 10,
  ...overrides,
})

describe("LapseNotice", () => {
  beforeEach(() => {
    Object.values(actions).forEach(a => a.mockReset().mockResolvedValue({ ok: true, value: undefined }))
  })

  it("shows nothing for a Member who has not lapsed", () => {
    const { container } = render(<LapseNotice status={status({})} exhibited={twelve} />)
    expect(container).toBeEmptyDOMElement()
  })

  it("during grace, prompts to renew or pick at most 10 Works to keep", () => {
    render(<LapseNotice status={status({ state: "grace", graceEndsAt: "2026-10-28T00:00:00Z" })} exhibited={twelve} />)

    expect(screen.getByText(/stays as it is until 28 October 2026/)).toBeInTheDocument()
    for (let i = 1; i <= 10; i++) fireEvent.click(screen.getByLabelText(`Keep Work at gallery position ${i}`))
    expect(screen.getByText("10 of 10 chosen")).toBeInTheDocument()
    expect(screen.getByLabelText("Keep Work at gallery position 11")).toBeDisabled()

    fireEvent.click(screen.getByRole("button", { name: /save my choice/i }))
    expect(actions.keepAfterLapse).toHaveBeenCalledWith(twelve.slice(0, 10).map(w => w.id))
  })

  it("after grace, explains that Series are hidden and nothing was deleted", () => {
    render(<LapseNotice status={status({ state: "lapsed", suspendedWorkCount: 2 })} exhibited={twelve.slice(0, 10)} />)

    expect(screen.getByText(/Series are hidden and 2 Works were taken out of your gallery/)).toBeInTheDocument()
    expect(screen.getByText(/Nothing was deleted/)).toBeInTheDocument()
  })

  it("after renewing, offers to restore the previous gallery", () => {
    render(<LapseNotice status={status({ canRestore: true, suspendedWorkCount: 2 })} exhibited={twelve.slice(0, 10)} />)

    fireEvent.click(screen.getByRole("button", { name: /restore previous gallery/i }))

    expect(actions.restorePreviousGallery).toHaveBeenCalled()
  })
})
