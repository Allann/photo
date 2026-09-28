"use client"
import { useState, type FormEvent } from "react"
import { Button } from "@/components/ui/button"
import type { SubmitResult } from "@/components/upload-form"
import type { CritiqueCriterion, CriterionType } from "@/lib/types"

export interface CritiqueSubmission {
  scores: { criterion: string; score: number }[]
  text: string
}

interface Props {
  criteria: CritiqueCriterion[]
  onSubmit: (critique: CritiqueSubmission) => Promise<SubmitResult>
}

const SCALE = Array.from({ length: 11 }, (_, i) => i)

const groups: { type: CriterionType; title: string; hint: string }[] = [
  { type: "technical", title: "Technical Scores", hint: "Craft: camera and editing skill" },
  { type: "subjective", title: "Subjective Scores", hint: "Vision: the eye behind the photo" },
]

/** Scores every Critique Criterion 0–10, with optional free text. Every criterion must be scored. */
export function CritiqueForm({ criteria, onSubmit }: Props) {
  const [scores, setScores] = useState<Record<string, number | undefined>>({})
  const [text, setText] = useState("")
  const [error, setError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)

  const complete = criteria.every(c => scores[c.code] !== undefined)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    if (!complete) return
    setSubmitting(true)
    setError(null)
    try {
      const result = await onSubmit({
        scores: criteria.map(c => ({ criterion: c.code, score: scores[c.code]! })),
        text,
      })
      if (!result.ok) setError(result.error)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-6">
      {groups.map(group => {
        const inGroup = criteria.filter(c => c.type === group.type)
        if (inGroup.length === 0) return null
        return (
          <fieldset key={group.type} className="space-y-3">
            <legend className="text-sm text-zinc-200">
              {group.title} <span className="text-xs text-zinc-500">· {group.hint}</span>
            </legend>
            {inGroup.map(c => (
              <div key={c.code} className="flex flex-col sm:flex-row sm:items-center gap-2">
                <span id={`criterion-${c.code}`} className="w-44 shrink-0 text-sm text-zinc-400">
                  {c.label}
                </span>
                <div role="radiogroup" aria-labelledby={`criterion-${c.code}`} className="flex flex-wrap gap-1">
                  {SCALE.map(n => {
                    const checked = scores[c.code] === n
                    return (
                      <label
                        key={n}
                        className={`w-7 h-7 flex items-center justify-center text-xs tabular-nums cursor-pointer border transition-colors has-focus-visible:ring-1 has-focus-visible:ring-amber-500 ${
                          checked
                            ? "bg-amber-500 border-amber-500 text-zinc-950"
                            : "border-zinc-700 text-zinc-400 hover:border-zinc-500"
                        }`}
                      >
                        <input
                          type="radio"
                          name={`score-${c.code}`}
                          value={n}
                          checked={checked}
                          onChange={() => setScores(s => ({ ...s, [c.code]: n }))}
                          aria-label={`${c.label} ${n}`}
                          className="sr-only"
                        />
                        {n}
                      </label>
                    )
                  })}
                </div>
              </div>
            ))}
          </fieldset>
        )
      })}

      <div>
        <label htmlFor="critique-text" className="block text-sm text-zinc-300 mb-2">
          Comments (optional)
        </label>
        <textarea
          id="critique-text"
          value={text}
          onChange={e => setText(e.target.value)}
          rows={4}
          maxLength={4000}
          placeholder="What works, and what would you change?"
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
        />
      </div>

      {error && <p role="alert" className="text-sm text-red-400">{error}</p>}
      {!complete && <p className="text-xs text-zinc-500">Score every criterion to submit.</p>}

      <Button
        type="submit"
        disabled={!complete || submitting}
        className="bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium"
      >
        {submitting ? "Submitting…" : "Submit Critique"}
      </Button>
    </form>
  )
}
