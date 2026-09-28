"use client"
import { signOut } from "next-auth/react"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { deleteAccount, requestDataExport } from "@/lib/actions/works"
import type { DataExportStatus } from "@/lib/types"

/** Download my data: request an export, then download it once the background job has written it. */
export function DataExportPanel({ latest }: { latest: DataExportStatus | null }) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function request() {
    setError(null)
    startTransition(async () => {
      const result = await requestDataExport()
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  return (
    <section aria-labelledby="export-heading" className="space-y-2">
      <h2 id="export-heading" className="text-sm font-medium text-zinc-100">Your data</h2>
      <p className="text-sm text-zinc-500">
        Download a copy of everything we hold about you: profile, Works and Versions, Series, Posts, Critiques,
        Appreciation, memberships, RSVPs and Shoot Invites.
      </p>
      {latest?.status === "ready" && (
        <p className="text-sm">
          <a href="/account/data-export" className="text-amber-500 hover:text-amber-400">Download your data (JSON)</a>
          <span className="text-zinc-500"> · prepared {new Date(latest.readyAt!).toLocaleString("en-AU")}</span>
        </p>
      )}
      {latest?.status === "pending" && (
        <p className="text-sm text-zinc-400">
          Preparing your export…{" "}
          <button type="button" onClick={() => router.refresh()} className="text-amber-500 hover:text-amber-400">Check again</button>
        </p>
      )}
      <button type="button" onClick={request} disabled={pending} className="text-sm text-amber-500 hover:text-amber-400 disabled:text-zinc-600">
        {pending ? "Requesting…" : latest ? "Prepare a new export" : "Prepare my data export"}
      </button>
      {error && <p role="alert" className="text-xs text-red-400">{error}</p>}
    </section>
  )
}

/** Delete my account, after an explicit confirmation, optionally keeping Posts anonymised. */
export function DeleteAccountPanel({ alias }: { alias: string }) {
  const [open, setOpen] = useState(false)
  const [keepPosts, setKeepPosts] = useState(false)
  const [confirmation, setConfirmation] = useState("")
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function remove() {
    setError(null)
    startTransition(async () => {
      const result = await deleteAccount(keepPosts)
      if (result.ok) await signOut({ callbackUrl: "/" })
      else setError(result.error)
    })
  }

  return (
    <section aria-labelledby="delete-heading" className="space-y-3 border-t border-zinc-800 pt-6">
      <h2 id="delete-heading" className="text-sm font-medium text-zinc-100">Delete account</h2>
      {!open ? (
        <button type="button" onClick={() => setOpen(true)} className="text-sm text-zinc-500 hover:text-red-400">
          Delete my account…
        </button>
      ) : (
        <div className="space-y-3 border border-red-900/60 bg-red-950/20 p-4 text-sm">
          <p className="text-zinc-300">
            This permanently deletes your account and personal data, your Works, Versions, Series and Member Gallery.
            Critiques and Appreciation you gave stay, shown as from a deleted member. Files on your computer are not affected.
          </p>
          <label className="flex items-start gap-2 text-zinc-300">
            <input type="checkbox" checked={keepPosts} onChange={e => setKeepPosts(e.target.checked)} className="mt-1 accent-amber-500" />
            <span>
              Keep my Posts in their Groups, anonymised. Each keeps only the Version it shows; nothing links them to you
              or to each other.
            </span>
          </label>
          <label className="block text-zinc-400">
            Type your alias, <span className="text-zinc-200">{alias}</span>, to confirm
            <input
              aria-label="Type your alias to confirm"
              value={confirmation}
              onChange={e => setConfirmation(e.target.value)}
              className="mt-1 block w-full bg-zinc-900 border border-zinc-700 text-zinc-100 px-2 py-1 focus:outline-none focus:border-zinc-500"
            />
          </label>
          <div className="flex gap-4">
            <button
              type="button"
              onClick={remove}
              disabled={pending || confirmation.trim() !== alias}
              className="text-red-400 hover:text-red-300 disabled:text-zinc-600"
            >
              {pending ? "Deleting…" : "Permanently delete my account"}
            </button>
            <button type="button" onClick={() => setOpen(false)} className="text-zinc-500 hover:text-zinc-300">Cancel</button>
          </div>
          {error && <p role="alert" className="text-xs text-red-400">{error}</p>}
        </div>
      )}
    </section>
  )
}
