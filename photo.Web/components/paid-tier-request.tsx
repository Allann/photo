"use client"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { requestPaidTier } from "@/lib/actions/membership"

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString("en-AU", { day: "numeric", month: "long", year: "numeric" })
}

/** What the Paid Tier adds, and a request the Site Admin grants by hand until billing exists. */
export function PaidTierRequest({ requestedAt }: { requestedAt: string | null }) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function request() {
    setError(null)
    startTransition(async () => {
      const result = await requestPaidTier()
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  return (
    <section className="border border-zinc-800 bg-zinc-900 p-5 space-y-3">
      <p className="text-xs uppercase tracking-wider text-amber-500">Paid Tier</p>
      <ul className="text-sm text-zinc-400 list-disc pl-5 space-y-1">
        <li>Exhibit as many Works as you like (the Free Tier allows 10)</li>
        <li>Series in your Member Gallery</li>
        <li>Every Version of a Follow-up, with before and after</li>
        <li>Start your own Group and be its Group Admin</li>
      </ul>
      {requestedAt ? (
        <p data-testid="paid-tier-requested" className="text-sm text-zinc-300">
          Requested on {formatDate(requestedAt)}. The Site Admin will switch it on for you.
        </p>
      ) : (
        <>
          <p className="text-sm text-zinc-500">There is no payment yet: ask, and the Site Admin switches it on.</p>
          <button
            type="button"
            onClick={request}
            disabled={pending}
            className="text-sm bg-amber-500 hover:bg-amber-600 disabled:bg-zinc-700 text-zinc-950 font-medium px-3 py-1.5"
          >
            {pending ? "Requesting…" : "Request Paid Tier"}
          </button>
        </>
      )}
      {error && <p role="alert" className="text-sm text-red-400">{error}</p>}
    </section>
  )
}
