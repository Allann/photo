"use client"
import { useRouter } from "next/navigation"
import { AddVersionForm } from "@/components/add-version-form"
import { addVersion } from "@/lib/actions/works"

/** Studio wiring: adds the Version to the given Work, then refreshes the progression. */
export function AddVersionPanel({ workId, nextNumber }: { workId: string; nextNumber: number }) {
  const router = useRouter()
  return (
    <AddVersionForm
      nextNumber={nextNumber}
      onSubmit={async form => {
        const result = await addVersion(workId, form)
        if (!result.ok) return result
        router.refresh()
        return { ok: true }
      }}
    />
  )
}
