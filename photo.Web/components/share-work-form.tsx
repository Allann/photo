"use client"
import { useRouter } from "next/navigation"
import { UploadForm } from "@/components/upload-form"
import { createPost, shareWork } from "@/lib/actions/works"
import type { Group } from "@/lib/types"

interface Props {
  groups: Group[]
  defaultGroupId?: string
}

export function ShareWorkForm({ groups, defaultGroupId }: Props) {
  const router = useRouter()

  return (
    <UploadForm
      groups={groups}
      defaultGroupId={defaultGroupId}
      onSubmit={async (form, post) => {
        const shared = await shareWork(form)
        if (!shared.ok) return shared

        if (!post.groupId) {
          router.push("/studio")
          return { ok: true }
        }

        const posted = await createPost(post.groupId, shared.value.id, post)
        if (!posted.ok) {
          // The Work exists either way; send the Member to the Studio to retry Posting.
          router.push("/studio")
          return { ok: false, error: `Shared to your Studio, but Posting failed: ${posted.error}` }
        }
        router.push(`/post/${posted.value.id}`)
        return { ok: true }
      }}
    />
  )
}
