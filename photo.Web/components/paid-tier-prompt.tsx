"use client"
import Link from "next/link"
import { usePathname } from "next/navigation"
import { useEffect, useRef } from "react"
import { signInPath } from "@/lib/sign-in"

interface Props {
  versionNumber: number
  versionCount: number
  ownerAlias: string
  viewerIsGuest: boolean
  onClose: () => void
}

/** Shown when a guest or Free Tier Member opens an earlier Version of a Follow-up. */
export function PaidTierPrompt({ versionNumber, versionCount, ownerAlias, viewerIsGuest, onClose }: Props) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const pathname = usePathname()

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog || dialog.open) return
    if (typeof dialog.showModal === "function") dialog.showModal()
    else dialog.setAttribute("open", "")
  }, [])

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby="paid-tier-title"
      onClose={onClose}
      onClick={e => { if (e.target === e.currentTarget) onClose() }}
      className="fixed inset-0 z-50 m-auto bg-zinc-900 border border-zinc-800 max-w-sm w-[calc(100%-2rem)] p-6 text-left backdrop:bg-black/80"
    >
      <p className="text-xs uppercase tracking-wider text-amber-500 mb-2">Paid Tier</p>
      <h2 id="paid-tier-title" className="text-base font-medium text-zinc-100">See how this Work progressed</h2>
      <p className="mt-2 text-sm text-zinc-400">
        Version {versionNumber} is one of {versionCount} Versions {ownerAlias} Posted here. Paid Tier Members can step
        through every Version, compare before and after, and see how the Critique scores changed.
      </p>
      <div className="mt-5 flex gap-3">
        <Link
          href={viewerIsGuest ? signInPath(pathname) : "/account"}
          className="bg-amber-500 hover:bg-amber-600 text-zinc-950 text-sm font-medium px-4 py-2"
        >
          {viewerIsGuest ? "Join and upgrade" : "Upgrade to Paid Tier"}
        </Link>
        <button type="button" onClick={onClose} className="text-sm text-zinc-400 hover:text-zinc-200 px-2">
          Not now
        </button>
      </div>
    </dialog>
  )
}
