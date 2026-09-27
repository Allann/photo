"use client"
import { useState } from "react"
import type { TaxonomyNode } from "@/lib/types"

interface Props {
  nodes: TaxonomyNode[]
  activeSlug?: string
  onNodeSelect: (node: TaxonomyNode) => void
}

function TreeNode({
  node,
  depth,
  activeSlug,
  onNodeSelect,
}: {
  node: TaxonomyNode
  depth: number
  activeSlug?: string
  onNodeSelect: (node: TaxonomyNode) => void
}) {
  const [expanded, setExpanded] = useState(false)
  const hasChildren = node.children.length > 0

  return (
    <div style={{ paddingLeft: depth * 12 }}>
      <div className="flex items-center gap-1 py-0.5">
        {hasChildren ? (
          <button
            aria-label={`${expanded ? "Collapse" : "Expand"} ${node.name}`}
            aria-expanded={expanded}
            onClick={() => setExpanded(e => !e)}
            className="w-4 text-xs text-zinc-500 hover:text-zinc-300 transition-colors"
          >
            {expanded ? "▼" : "▶"}
          </button>
        ) : (
          <span className="w-4" />
        )}
        <button
          onClick={() => onNodeSelect(node)}
          className={`text-sm text-left transition-colors ${
            node.slug === activeSlug
              ? "text-zinc-100 font-medium"
              : "text-zinc-400 hover:text-zinc-100"
          }`}
        >
          {node.name}
        </button>
      </div>
      {expanded &&
        node.children.map(child => (
          <TreeNode
            key={child.id}
            node={child}
            depth={depth + 1}
            activeSlug={activeSlug}
            onNodeSelect={onNodeSelect}
          />
        ))}
    </div>
  )
}

export function TaxonomyTree({ nodes, activeSlug, onNodeSelect }: Props) {
  return (
    <nav>
      {nodes.map(node => (
        <TreeNode
          key={node.id}
          node={node}
          depth={0}
          activeSlug={activeSlug}
          onNodeSelect={onNodeSelect}
        />
      ))}
    </nav>
  )
}
