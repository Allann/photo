import { renderHook, waitFor } from "@testing-library/react"
import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createElement, type ReactNode } from "react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import { useTaxonomyTree, useGroups } from "@/lib/api/taxonomy"
import type { TaxonomyNode, Group } from "@/lib/types"

const mockNodes: TaxonomyNode[] = [
  {
    id: "1",
    name: "Australia",
    slug: "australia",
    path: "australia",
    parentId: null,
    children: [
      {
        id: "2",
        name: "Queensland",
        slug: "queensland",
        path: "australia.queensland",
        parentId: "1",
        children: [],
      },
    ],
  },
]

const mockGroups: Group[] = [
  {
    id: "g1",
    name: "Brisbane Street",
    status: "Active",
    memberCount: 12,
    taxonomyPath: "Australia · Queensland",
    taxonomyNodeIds: ["2"],
    isMember: false,
  },
]

function wrapper({ children }: { children: ReactNode }) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return createElement(QueryClientProvider, { client: qc }, children)
}

beforeEach(() => {
  vi.stubGlobal("fetch", vi.fn())
})

describe("useTaxonomyTree", () => {
  it("fetches GET /taxonomy/ and returns the node array", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockNodes), { status: 200 })
    )

    const { result } = renderHook(() => useTaxonomyTree(), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockNodes)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/taxonomy/"),
      expect.any(Object)
    )
  })
})

describe("useGroups", () => {
  it("fetches GET /groups?taxonomyNodeId={nodeId} when nodeId is provided", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockGroups), { status: 200 })
    )

    const { result } = renderHook(() => useGroups("1"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockGroups)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/groups?taxonomyNodeId=1"),
      expect.any(Object)
    )
  })

  it("does not fetch when nodeId is empty", () => {
    const { result } = renderHook(() => useGroups(""), { wrapper })
    expect(result.current.fetchStatus).toBe("idle")
    expect(fetch).not.toHaveBeenCalled()
  })
})
