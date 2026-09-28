"use client"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import {
  removeCritique,
  removePostFromGroup,
  report,
  resolveReport,
  setPinned,
  type ActionResult,
} from "@/lib/actions/works"

function useAction() {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function run(action: () => Promise<ActionResult>, after: () => void = () => router.refresh()) {
    setError(null)
    startTransition(async () => {
      const result = await action()
      if (result.ok) after()
      else setError(result.error)
    })
  }

  return { run, error, pending, router }
}

/** Lets any signed-in Member report a Post or Critique as inappropriate, with a reason. */
export function ReportButton({ target, label = "Report" }: { target: { postId: string } | { critiqueId: string }; label?: string }) {
  const { run, error, pending } = useAction()
  const [open, setOpen] = useState(false)
  const [reason, setReason] = useState("")
  const [sent, setSent] = useState(false)

  if (sent) return <p className="text-xs text-zinc-500">Reported. The Group Admins will take a look.</p>

  if (!open) {
    return (
      <button type="button" onClick={() => setOpen(true)} className="text-xs text-zinc-600 hover:text-red-400">
        {label}
      </button>
    )
  }

  return (
    <div className="space-y-2">
      <textarea
        aria-label="Why are you reporting this?"
        value={reason}
        onChange={e => setReason(e.target.value)}
        maxLength={1000}
        rows={2}
        placeholder="Why is this inappropriate?"
        className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-2 py-1 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
      />
      <div className="flex gap-3 text-xs">
        <button
          type="button"
          disabled={pending || !reason.trim()}
          onClick={() => run(() => report(target, reason), () => setSent(true))}
          className="text-red-400 hover:text-red-300 disabled:text-zinc-600"
        >
          {pending ? "Sending…" : "Send report"}
        </button>
        <button type="button" onClick={() => setOpen(false)} className="text-zinc-500 hover:text-zinc-300">Cancel</button>
      </div>
      {error && <p className="text-xs text-red-400">{error}</p>}
    </div>
  )
}

/** Group Admin controls on a Post in their Group: pin or unpin, and remove. */
export function ModeratePost({ groupId, postId, pinned }: { groupId: string; postId: string; pinned: boolean }) {
  const { run, error, pending, router } = useAction()
  const [confirming, setConfirming] = useState(false)

  return (
    <div className="border border-zinc-800 p-3 text-xs space-y-2" aria-label="Group Admin">
      <p className="uppercase tracking-wider text-zinc-500">Group Admin</p>
      <div className="flex flex-wrap gap-4">
        <button type="button" disabled={pending} onClick={() => run(() => setPinned(groupId, postId, !pinned))} className="text-amber-500 hover:text-amber-400">
          {pinned ? "Unpin" : "Pin to top of Group"}
        </button>
        {confirming ? (
          <span className="flex gap-3">
            <button
              type="button"
              disabled={pending}
              onClick={() => run(() => removePostFromGroup(groupId, postId), () => router.push(`/groups/${groupId}`))}
              className="text-red-400 hover:text-red-300"
            >
              Confirm removal
            </button>
            <button type="button" onClick={() => setConfirming(false)} className="text-zinc-500 hover:text-zinc-300">Cancel</button>
          </span>
        ) : (
          <button type="button" onClick={() => setConfirming(true)} className="text-zinc-500 hover:text-red-400">
            Remove Post from Group
          </button>
        )}
      </div>
      {error && <p className="text-red-400">{error}</p>}
    </div>
  )
}

/** Group Admin control to remove an abusive Critique. */
export function RemoveCritiqueButton({ groupId, postId, critiqueId }: { groupId: string; postId: string; critiqueId: string }) {
  const { run, error, pending } = useAction()
  return (
    <span>
      <button
        type="button"
        disabled={pending}
        onClick={() => run(() => removeCritique(groupId, postId, critiqueId))}
        className="text-xs text-zinc-600 hover:text-red-400"
      >
        {pending ? "Removing…" : "Remove Critique"}
      </button>
      {error && <span className="ml-2 text-xs text-red-400">{error}</span>}
    </span>
  )
}

/** Marks a Report as dealt with, with an optional note. */
export function ResolveReportButton({ groupId, reportId }: { groupId: string; reportId: string }) {
  const { run, error, pending } = useAction()
  const [note, setNote] = useState("")

  return (
    <div className="flex flex-wrap items-center gap-2 text-xs">
      <input
        aria-label="Resolution note"
        value={note}
        onChange={e => setNote(e.target.value)}
        maxLength={1000}
        placeholder="Note (optional)"
        className="bg-zinc-900 border border-zinc-700 text-zinc-100 px-2 py-1 placeholder-zinc-600 focus:outline-none focus:border-zinc-500"
      />
      <button type="button" disabled={pending} onClick={() => run(() => resolveReport(groupId, reportId, note))} className="text-amber-500 hover:text-amber-400">
        {pending ? "Saving…" : "Mark resolved"}
      </button>
      {error && <span className="text-red-400">{error}</span>}
    </div>
  )
}
