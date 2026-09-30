import type { TaxonomyNode } from "@/lib/types"

export interface FlatNode {
  id: string
  name: string
  /** "Landscape › Coastal": the node's ancestry, for pickers. */
  label: string
  depth: number
}

/** The taxonomy tree in display order, each node labelled with its ancestry. */
export function flattenTaxonomy(nodes: TaxonomyNode[], parents: string[] = []): FlatNode[] {
  return nodes.flatMap(n => [
    { id: n.id, name: n.name, label: [...parents, n.name].join(" › "), depth: parents.length },
    ...flattenTaxonomy(n.children ?? [], [...parents, n.name]),
  ])
}
