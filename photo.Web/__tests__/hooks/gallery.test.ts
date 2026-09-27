import { renderHook, waitFor } from "@testing-library/react"
import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createElement, type ReactNode } from "react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import { useGallery } from "@/lib/api/gallery"
import type { Gallery } from "@/lib/types"

const mockGallery: Gallery = {
  memberId: "m1",
  alias: "shutterbug",
  exhibitedCount: 1,
  page: 1,
  pageSize: 100,
  works: [
    {
      workId: "w1",
      position: 1,
      versionId: "v1",
      versionNumber: 1,
      thumbnailId: "m1/abc-thumb.jpg",
      imageId: "m1/abc-thumb.jpg",
      exif: { shutterSpeed: "1/250", aperture: "5.6", iso: 400, focalLength: "400", make: "Canon", model: "EOS R5", dateShot: null },
      shootingContext: "Golden hour",
      exhibitedAt: "2026-06-01T10:00:00Z",
    },
  ],
}

function wrapper({ children }: { children: ReactNode }) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return createElement(QueryClientProvider, { client: qc }, children)
}

beforeEach(() => {
  vi.stubGlobal("fetch", vi.fn())
})

describe("useGallery", () => {
  it("fetches GET /members/{memberId}/gallery", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockGallery), { status: 200 })
    )

    const { result } = renderHook(() => useGallery("m1"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockGallery)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/members/m1/gallery"),
      expect.objectContaining({ headers: {} })
    )
  })

  it("sends the Member's token so signed-in viewers get full resolution", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockGallery), { status: 200 })
    )

    const { result } = renderHook(() => useGallery("m1", "tok"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(fetch).toHaveBeenCalledWith(
      expect.any(String),
      expect.objectContaining({ headers: { Authorization: "Bearer tok" } })
    )
  })

  it("waits until enabled (the session has resolved)", () => {
    const { result } = renderHook(() => useGallery("m1", undefined, false), { wrapper })
    expect(result.current.fetchStatus).toBe("idle")
    expect(fetch).not.toHaveBeenCalled()
  })
})
