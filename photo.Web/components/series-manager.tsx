"use client"
import Image from "next/image"
import Link from "next/link"
import { useRouter } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import {
  createSeries,
  deleteSeries,
  reorderSeries,
  setSeriesWorks,
  updateSeries,
  type ActionResult,
} from "@/lib/actions/works"
import { getImageSrc } from "@/lib/image"
import type { Series, Work } from "@/lib/types"

interface Props {
  series: Series[]
  /** The Member's Exhibited Works; only these can be in a Series. */
  exhibited: Work[]
  isPaidTier: boolean
  /** Hidden from the Member Gallery after a Paid Tier lapse; kept here until the Member renews. */
  hidden?: boolean
}

function moved<T>(items: T[], index: number, delta: -1 | 1): T[] {
  const next = [...items]
  const [item] = next.splice(index, 1)
  next.splice(index + delta, 0, item)
  return next
}

/** Studio management of Series: named, ordered selections of Exhibited Works (Paid Tier). */
export function SeriesManager({ series, exhibited, isPaidTier, hidden = false }: Props) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()
  const [name, setName] = useState("")
  const [description, setDescription] = useState("")

  function run(action: () => Promise<ActionResult<unknown>>, after?: () => void) {
    setError(null)
    startTransition(async () => {
      const result = await action()
      if (!result.ok) {
        setError(result.error)
        return
      }
      after?.()
      router.refresh()
    })
  }

  function create(e: FormEvent) {
    e.preventDefault()
    run(() => createSeries(name, description), () => { setName(""); setDescription("") })
  }

  return (
    <section aria-labelledby="series-heading" className="mb-10 space-y-4">
      <h2 id="series-heading" className="text-sm font-medium text-zinc-300">Series</h2>

      {!isPaidTier && (
        <div className="border border-zinc-800 bg-zinc-900/50 p-4 text-sm">
          <p className="text-xs uppercase tracking-wider text-amber-500 mb-1">Paid Tier</p>
          <p className="text-zinc-400">
            Group your Exhibited Works into named, ordered Series in your Member Gallery.{" "}
            <Link href="/account" className="text-amber-500 hover:text-amber-400">Upgrade to Paid Tier</Link>
          </p>
        </div>
      )}

      {hidden && series.length > 0 && (
        <p className="text-xs text-zinc-500">Hidden from your Member Gallery until you renew. Nothing has been deleted.</p>
      )}

      {series.length > 0 && (
        <ol className="space-y-3">
          {series.map((s, i) => (
            <li key={s.id}>
              <SeriesEditor
                series={s}
                exhibited={exhibited}
                editable={isPaidTier}
                pending={pending}
                run={run}
                onMove={
                  isPaidTier && series.length > 1
                    ? delta => run(() => reorderSeries(moved(series.map(x => x.id), i, delta)))
                    : undefined
                }
                isFirst={i === 0}
                isLast={i === series.length - 1}
              />
            </li>
          ))}
        </ol>
      )}

      {isPaidTier && (
        <form onSubmit={create} className="flex flex-col sm:flex-row gap-2">
          <input
            aria-label="New Series name"
            value={name}
            onChange={e => setName(e.target.value)}
            maxLength={100}
            placeholder="New Series name"
            className="flex-1 bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-1.5 placeholder-zinc-600 focus:outline-none focus:border-zinc-500"
          />
          <input
            aria-label="New Series description"
            value={description}
            onChange={e => setDescription(e.target.value)}
            maxLength={1000}
            placeholder="Description (optional)"
            className="flex-1 bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-1.5 placeholder-zinc-600 focus:outline-none focus:border-zinc-500"
          />
          <button
            type="submit"
            disabled={pending || !name.trim()}
            className="text-sm text-amber-500 hover:text-amber-400 disabled:text-zinc-600 px-2"
          >
            Create Series
          </button>
        </form>
      )}

      {error && <p role="alert" className="text-xs text-red-400">{error}</p>}
    </section>
  )
}

interface EditorProps {
  series: Series
  exhibited: Work[]
  editable: boolean
  pending: boolean
  run: (action: () => Promise<ActionResult<unknown>>, after?: () => void) => void
  onMove?: (delta: -1 | 1) => void
  isFirst: boolean
  isLast: boolean
}

function SeriesEditor({ series, exhibited, editable, pending, run, onMove, isFirst, isLast }: EditorProps) {
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(series.name)
  const [description, setDescription] = useState(series.description ?? "")
  const byId = new Map(exhibited.map(w => [w.id, w]))
  const works = series.workIds.map(id => byId.get(id)).filter((w): w is Work => !!w)
  const addable = exhibited.filter(w => !series.workIds.includes(w.id))
  const setWorks = (ids: string[]) => run(() => setSeriesWorks(series.id, ids))

  return (
    <div className="border border-zinc-800 bg-zinc-900 p-3 space-y-3" aria-label={`Series ${series.name}`}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        {editing ? (
          <form
            className="flex-1 space-y-2"
            onSubmit={e => {
              e.preventDefault()
              run(() => updateSeries(series.id, { name, description }), () => setEditing(false))
            }}
          >
            <input
              aria-label="Series name"
              value={name}
              onChange={e => setName(e.target.value)}
              maxLength={100}
              className="w-full bg-zinc-950 border border-zinc-700 text-zinc-100 text-sm px-2 py-1 focus:outline-none focus:border-zinc-500"
            />
            <textarea
              aria-label="Series description"
              value={description}
              onChange={e => setDescription(e.target.value)}
              maxLength={1000}
              rows={2}
              className="w-full bg-zinc-950 border border-zinc-700 text-zinc-100 text-sm px-2 py-1 focus:outline-none focus:border-zinc-500 resize-none"
            />
            <div className="flex gap-3 text-xs">
              <button type="submit" disabled={pending} className="text-amber-500 hover:text-amber-400">Save</button>
              <button type="button" onClick={() => setEditing(false)} className="text-zinc-500 hover:text-zinc-300">Cancel</button>
            </div>
          </form>
        ) : (
          <div>
            <p className="text-sm text-zinc-100">{series.name}</p>
            {series.description && <p className="text-xs text-zinc-500 mt-0.5">{series.description}</p>}
          </div>
        )}
        <div className="flex gap-3 text-xs text-zinc-500">
          {onMove && (
            <>
              <button type="button" aria-label={`Move ${series.name} up`} disabled={pending || isFirst} onClick={() => onMove(-1)} className="hover:text-zinc-200 disabled:opacity-30">↑</button>
              <button type="button" aria-label={`Move ${series.name} down`} disabled={pending || isLast} onClick={() => onMove(1)} className="hover:text-zinc-200 disabled:opacity-30">↓</button>
            </>
          )}
          {editable && !editing && (
            <button type="button" onClick={() => setEditing(true)} className="hover:text-zinc-200">Edit</button>
          )}
          <button type="button" disabled={pending} onClick={() => run(() => deleteSeries(series.id))} className="hover:text-red-400">
            Delete
          </button>
        </div>
      </div>

      {works.length === 0 ? (
        <p className="text-xs text-zinc-600">No Works in this Series yet.</p>
      ) : (
        <ol className="flex gap-2 overflow-x-auto pb-1">
          {works.map((work, i) => (
            <li key={work.id} className="shrink-0 w-28 bg-zinc-950 border border-zinc-800">
              <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
                <Image src={getImageSrc(work.currentVersion.thumbnailId)} alt="" fill className="object-cover" unoptimized />
              </div>
              {editable && (
                <div className="flex items-center justify-between px-1.5 py-1 text-xs text-zinc-500">
                  <button type="button" aria-label={`Move Work ${i + 1} earlier`} disabled={pending || i === 0} onClick={() => setWorks(moved(series.workIds, i, -1))} className="hover:text-zinc-200 disabled:opacity-30">←</button>
                  <button type="button" aria-label={`Remove Work ${i + 1} from ${series.name}`} disabled={pending} onClick={() => setWorks(series.workIds.filter(id => id !== work.id))} className="hover:text-red-400">×</button>
                  <button type="button" aria-label={`Move Work ${i + 1} later`} disabled={pending || i === works.length - 1} onClick={() => setWorks(moved(series.workIds, i, 1))} className="hover:text-zinc-200 disabled:opacity-30">→</button>
                </div>
              )}
            </li>
          ))}
        </ol>
      )}

      {editable && addable.length > 0 && (
        <label className="flex items-center gap-2 text-xs text-zinc-500">
          Add an Exhibited Work
          <select
            value=""
            disabled={pending}
            onChange={e => e.target.value && setWorks([...series.workIds, e.target.value])}
            className="bg-zinc-950 border border-zinc-700 text-zinc-200 px-2 py-1"
          >
            <option value="">Choose…</option>
            {addable.map(w => (
              <option key={w.id} value={w.id}>
                {w.shootingContext ? w.shootingContext.slice(0, 40) : `Gallery position ${w.galleryPosition}`}
              </option>
            ))}
          </select>
        </label>
      )}
    </div>
  )
}
