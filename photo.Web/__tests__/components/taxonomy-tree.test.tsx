import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { TaxonomyTree } from "@/components/taxonomy-tree"
import type { TaxonomyNode } from "@/lib/types"

const nodes: TaxonomyNode[] = [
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

describe("TaxonomyTree", () => {
  it("renders root nodes", () => {
    render(<TaxonomyTree nodes={nodes} onNodeSelect={vi.fn()} />)
    expect(screen.getByText("Australia")).toBeInTheDocument()
  })

  it("expands to show children on toggle click", () => {
    render(<TaxonomyTree nodes={nodes} onNodeSelect={vi.fn()} />)
    expect(screen.queryByText("Queensland")).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole("button", { name: "Expand Australia" }))
    expect(screen.getByText("Queensland")).toBeInTheDocument()
  })

  it("calls onNodeSelect when a node is clicked", () => {
    const onSelect = vi.fn()
    render(<TaxonomyTree nodes={nodes} onNodeSelect={onSelect} />)

    fireEvent.click(screen.getByText("Australia"))
    expect(onSelect).toHaveBeenCalledWith(nodes[0])
  })
})
