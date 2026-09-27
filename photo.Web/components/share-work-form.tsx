"use client"
import { useRouter } from "next/navigation"
import { UploadForm } from "@/components/upload-form"
import { shareWork } from "@/lib/actions/works"

export function ShareWorkForm() {
  const router = useRouter()

  return (
    <UploadForm
      onSubmit={async form => {
        const result = await shareWork(form)
        if (!result.ok) return result
        router.push(`/studio?shared=${result.value.id}`)
        return { ok: true }
      }}
    />
  )
}
