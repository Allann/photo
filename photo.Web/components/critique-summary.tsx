import type { Critique, CritiqueAggregate } from "@/lib/types"

/** Mean score per criterion across a Post's Critiques. */
export function CritiqueAggregatePanel({ aggregate }: { aggregate: CritiqueAggregate }) {
  if (aggregate.critiqueCount === 0) {
    return <p className="text-sm text-zinc-500">No Critiques yet.</p>
  }

  return (
    <div className="space-y-2" aria-label="Average scores">
      <p className="text-xs text-zinc-500">
        Average of {aggregate.critiqueCount} {aggregate.critiqueCount === 1 ? "Critique" : "Critiques"}
      </p>
      {aggregate.criteria.map(c => (
        <div key={c.criterion} className="flex items-center gap-3 text-sm">
          <span className="w-44 shrink-0 text-zinc-400">{c.label}</span>
          <div className="flex-1 h-1.5 bg-zinc-800 rounded-full overflow-hidden">
            <div className="h-full bg-amber-500" style={{ width: `${c.mean * 10}%` }} />
          </div>
          <span className="w-10 text-right tabular-nums text-zinc-200">{c.mean.toFixed(1)}</span>
        </div>
      ))}
    </div>
  )
}

export function CritiqueList({
  critiques,
  actions,
}: {
  critiques: Critique[]
  /** Per-Critique controls, such as reporting or removing it. */
  actions?: (critique: Critique) => React.ReactNode
}) {
  if (critiques.length === 0) return null

  return (
    <ol className="space-y-4">
      {critiques.map(c => (
        <li key={c.id} className="border-t border-zinc-800 pt-4 space-y-2">
          <p className="text-sm text-zinc-200">
            {c.criticAlias}
            <span className="ml-2 text-xs text-zinc-500">
              {new Date(c.submittedAt).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })}
            </span>
          </p>
          {c.text && <p className="text-sm text-zinc-300 whitespace-pre-line">{c.text}</p>}
          <div className="flex flex-wrap gap-1">
            {c.scores.map(s => (
              <span key={s.criterion} className="text-xs bg-zinc-800 text-zinc-300 px-2 py-0.5 rounded-full">
                {s.label} {s.score}
              </span>
            ))}
          </div>
          {actions?.(c)}
        </li>
      ))}
    </ol>
  )
}
