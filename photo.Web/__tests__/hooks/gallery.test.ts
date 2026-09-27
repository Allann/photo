import { renderHook, waitFor } from "@testing-library/react"
import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createElement, type ReactNode } from "react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import { useGallery } from "@/lib/api/gallery"
import type { GalleryPost } from "@/lib/types"

const mockPosts: GalleryPost[] = [
  {
    id: "p1",
    memberId: "m1",
    memberAlias: "shutterbug",
    groupId: "g1",
    workId: "w1",
    versionId: "v1",
    versionNumber: 1,
    groupName: "Brisbane Street",
    masterId: "m1/abc-master.jpg",
    thumbnailId: "m1/abc-thumb.jpg",
    shootingContext: "Golden hour",
    critiqueRequested: false,
    ownerApproved: true,
    appreciationCount: 4,
    exif: null,
    postedAt: "2026-06-01T10:00:00Z",
  },
]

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
      new Response(JSON.stringify(mockPosts), { status: 200 })
    )

    const { result } = renderHook(() => useGallery("m1"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockPosts)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/members/m1/gallery"),
      expect.any(Object)
    )
  })
})
