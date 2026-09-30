"use client"
import type { FlatNode } from "@/lib/taxonomy"

interface Props {
  nodes: FlatNode[]
  value: string[]
  onChange: (ids: string[]) => void
  legend: string
}

/** The taxonomy tree as indented checkboxes, for linking a Group to one or more nodes. */
export function NodeChecklist({ nodes, value, onChange, legend }: Props) {
  function toggle(id: string) {
    onChange(value.includes(id) ? value.filter(x => x !== id) : [...value, id])
  }

  return (
    <fieldset>
      <legend className="block text-xs text-zinc-400 mb-1">{legend}</legend>
      <div className="max-h-48 overflow-y-auto border border-zinc-800 p-2 space-y-1">
        {nodes.map(n => (
          <label key={n.id} className="flex items-center gap-2 text-sm text-zinc-300" style={{ paddingLeft: n.depth * 16 }}>
            <input type="checkbox" className="accent-amber-500" checked={value.includes(n.id)} onChange={() => toggle(n.id)} />
            {n.name}
          </label>
        ))}
      </div>
    </fieldset>
  )
}
