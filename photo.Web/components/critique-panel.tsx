"use client"
import { useRouter } from "next/navigation"
import { CritiqueForm } from "@/components/critique-form"
import { submitCritique } from "@/lib/actions/works"
import type { CritiqueCriterion } from "@/lib/types"

/** Post page wiring: submits the Critique, then refreshes to show it in the list and summary. */
export function CritiquePanel({ postId, criteria }: { postId: string; criteria: CritiqueCriterion[] }) {
  const router = useRouter()
  return (
    <CritiqueForm
      criteria={criteria}
      onSubmit={async critique => {
        const result = await submitCritique(postId, critique)
        if (!result.ok) return result
        router.refresh()
        return { ok: true }
      }}
    />
  )
}
