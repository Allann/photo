"use client"
import { useRouter } from "next/navigation"
import { useState } from "react"
import { deleteWorkOrVersion, getDeletionCost } from "@/lib/actions/works"
import { describeDeletionCost } from "@/lib/deletion-cost"

interface Props {
  workId: string
  /** Omit to delete the whole Work. */
  versionId?: string
  label: string
}

/**
 * Deletes a Version or a whole Work after showing the owner what goes with it
 * (Posts per Group, with their Critiques). Local files on Desktop are never affected.
 */
export function DeleteWithCost({ workId, versionId, label }: Props) {
  const router = useRouter()
  const [summary, setSummary] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function ask() {
    setBusy(true)
    setError(null)
    const cost = await getDeletionCost(workId, versionId)
    setBusy(false)
    if (cost.ok) setSummary(describeDeletionCost(cost.value))
    else setError(cost.error)
  }

  async function confirm() {
    setBusy(true)
    setError(null)
    const result = await deleteWorkOrVersion(workId, versionId)
    setBusy(false)
    if (!result.ok) {
      setError(result.error)
      return
    }
    setSummary(null)
    if (result.value.workDeleted) router.push("/studio")
    else router.refresh()
  }

  return (
    <div className="text-xs">
      {summary === null ? (
        <button type="button" onClick={ask} disabled={busy} className="text-zinc-500 hover:text-red-400">
          {busy ? "Checking…" : label}
        </button>
      ) : (
        <div role="alertdialog" aria-label={`${label}?`} className="space-y-2 border border-red-900/60 bg-red-950/20 p-3">
          <p className="text-sm text-zinc-300">{summary}</p>
          <p className="text-zinc-500">This cannot be undone.</p>
          <div className="flex gap-4">
            <button type="button" onClick={confirm} disabled={busy} className="text-red-400 hover:text-red-300">
              {busy ? "Deleting…" : `Yes, ${label.toLowerCase()}`}
            </button>
            <button type="button" onClick={() => setSummary(null)} className="text-zinc-500 hover:text-zinc-300">
              Cancel
            </button>
          </div>
        </div>
      )}
      {error && <p className="mt-1 text-red-400">{error}</p>}
    </div>
  )
}
