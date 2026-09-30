import { describe, expect, it } from "vitest"
import { flattenTaxonomy } from "@/lib/taxonomy"

describe("flattenTaxonomy", () => {
  it("lists nodes depth-first, labelled with their ancestry", () => {
    const leaf = (id: string, name: string) => ({ id, name, slug: id, path: "", parentId: null, children: [] })
    const tree = [{ ...leaf("a", "Landscape"), children: [leaf("b", "Coastal")] }, leaf("c", "Urban")]

    expect(flattenTaxonomy(tree)).toEqual([
      { id: "a", name: "Landscape", label: "Landscape", depth: 0 },
      { id: "b", name: "Coastal", label: "Landscape › Coastal", depth: 1 },
      { id: "c", name: "Urban", label: "Urban", depth: 0 },
    ])
  })
})
