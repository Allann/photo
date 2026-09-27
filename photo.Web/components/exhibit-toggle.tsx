"use client"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { setExhibited } from "@/lib/actions/works"
import type { Work } from "@/lib/types"

/** Exhibiting is the owner's consent for anyone, including guests, to view the Work in their Member Gallery. */
export function ExhibitToggle({ work, limitReached }: { work: Work; limitReached: boolean }) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()
  const blocked = !work.exhibited && limitReached

  function toggle() {
    setError(null)
    startTransition(async () => {
      const result = await setExhibited(work.id, !work.exhibited)
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  return (
    <div>
      <button
        type="button"
        onClick={toggle}
        disabled={pending || blocked}
        title={blocked ? "Free Tier limit reached — un-Exhibit a Work first" : undefined}
        className="text-xs text-amber-500 hover:text-amber-400 disabled:text-zinc-600"
      >
        {pending ? "Saving…" : work.exhibited ? "Un-Exhibit" : "Exhibit in Gallery"}
      </button>
      {error && <p className="mt-1 text-xs text-red-400">{error}</p>}
    </div>
  )
}
