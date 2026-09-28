"use client"
import Image from "next/image"
import Link from "next/link"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { keepAfterLapse, restorePreviousGallery, type ActionResult } from "@/lib/actions/works"
import { getImageSrc } from "@/lib/image"
import type { LapseStatus, Work } from "@/lib/types"

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString("en-AU", { day: "numeric", month: "long", year: "numeric" })
}

/**
 * The Studio's notice about a Paid Tier lapse: during the grace period, a prompt to renew or pick the
 * Works to keep; afterwards, what is hidden; and after renewing, "Restore previous gallery".
 */
export function LapseNotice({ status, exhibited }: { status: LapseStatus; exhibited: Work[] }) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()
  const [picked, setPicked] = useState<string[]>(status.keptWorkIds)

  function run(action: () => Promise<ActionResult<unknown>>) {
    setError(null)
    startTransition(async () => {
      const result = await action()
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  function toggle(id: string) {
    setPicked(p => (p.includes(id) ? p.filter(x => x !== id) : p.length < status.keepLimit ? [...p, id] : p))
  }

  if (status.canRestore) {
    return (
      <Notice>
        <p className="text-zinc-300">
          Welcome back. {status.suspendedWorkCount} {status.suspendedWorkCount === 1 ? "Work was" : "Works were"} taken out
          of your gallery when your Paid Tier ended.
        </p>
        <button
          type="button"
          onClick={() => run(restorePreviousGallery)}
          disabled={pending}
          className="mt-3 bg-amber-500 hover:bg-amber-600 text-zinc-950 text-sm font-medium px-4 py-1.5"
        >
          {pending ? "Restoring…" : "Restore previous gallery"}
        </button>
        {error && <p role="alert" className="mt-2 text-xs text-red-400">{error}</p>}
      </Notice>
    )
  }

  if (status.state === "lapsed") {
    return (
      <Notice>
        <p className="text-zinc-300">
          Your Paid Tier has ended. Your Series are hidden
          {status.suspendedWorkCount > 0 &&
            ` and ${status.suspendedWorkCount} ${status.suspendedWorkCount === 1 ? "Work was" : "Works were"} taken out of your gallery`}
          . Nothing was deleted: <Link href="/account" className="text-amber-500 hover:text-amber-400">renew</Link> to
          bring them back.
        </p>
      </Notice>
    )
  }

  if (status.state !== "grace" || !status.graceEndsAt) return null

  const overLimit = exhibited.length > status.keepLimit

  return (
    <Notice>
      <p className="text-zinc-300">
        Your Paid Tier has ended. Your gallery stays as it is until {formatDate(status.graceEndsAt)}.{" "}
        <Link href="/account" className="text-amber-500 hover:text-amber-400">Renew</Link>
        {overLimit
          ? `, or choose the ${status.keepLimit} Works to keep Exhibited. Otherwise the first ${status.keepLimit} in your gallery order stay; the rest are kept safe, not deleted, and your Series are hidden until you renew.`
          : " to keep your Series showing; they are hidden, not deleted, after that date."}
      </p>

      {overLimit && (
        <>
          <p className="mt-3 text-xs text-zinc-500" aria-live="polite">
            {picked.length} of {status.keepLimit} chosen
          </p>
          <ul className="mt-2 grid grid-cols-3 sm:grid-cols-6 gap-2">
            {exhibited.map(work => {
              const checked = picked.includes(work.id)
              return (
                <li key={work.id}>
                  <label className={`block cursor-pointer border ${checked ? "border-amber-500" : "border-zinc-800"}`}>
                    <input
                      type="checkbox"
                      className="sr-only"
                      checked={checked}
                      disabled={!checked && picked.length >= status.keepLimit}
                      onChange={() => toggle(work.id)}
                      aria-label={`Keep Work at gallery position ${work.galleryPosition}`}
                    />
                    <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
                      <Image src={getImageSrc(work.currentVersion.thumbnailId)} alt="" fill className="object-cover" unoptimized />
                    </div>
                  </label>
                </li>
              )
            })}
          </ul>
          <button
            type="button"
            onClick={() => run(() => keepAfterLapse(picked))}
            disabled={pending}
            className="mt-3 text-sm text-amber-500 hover:text-amber-400 disabled:text-zinc-600"
          >
            {pending ? "Saving…" : "Save my choice"}
          </button>
        </>
      )}
      {error && <p role="alert" className="mt-2 text-xs text-red-400">{error}</p>}
    </Notice>
  )
}

function Notice({ children }: { children: React.ReactNode }) {
  return (
    <section aria-label="Paid Tier" className="mb-8 border border-amber-500/40 bg-amber-500/5 p-4 text-sm">
      {children}
    </section>
  )
}
