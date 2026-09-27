"use client"
import { useRouter } from "next/navigation"
import { useState } from "react"
import { PostToGroupFields, noPost, type PostChoice } from "@/components/post-to-group-fields"
import { createPost } from "@/lib/actions/works"
import type { Group, Work } from "@/lib/types"

/** Studio control that Posts the Work's current Version to one of the Member's Groups. */
export function PostWorkPanel({ work, groups }: { work: Work; groups: Group[] }) {
  const router = useRouter()
  const [open, setOpen] = useState(false)
  const [choice, setChoice] = useState<PostChoice>(noPost)
  const [error, setError] = useState<string | null>(null)
  const [posting, setPosting] = useState(false)

  if (!open) {
    return (
      <button onClick={() => setOpen(true)} className="text-xs text-amber-500 hover:text-amber-400">
        Post to a Group…
      </button>
    )
  }

  async function post() {
    setPosting(true)
    setError(null)
    const result = await createPost(choice.groupId, work.id, choice)
    setPosting(false)
    if (result.ok) router.push(`/post/${result.value.id}`)
    else setError(result.error)
  }

  return (
    <div className="border-t border-zinc-800 pt-3 space-y-3">
      <PostToGroupFields groups={groups} value={choice} onChange={setChoice} />
      {error && <p className="text-xs text-red-400">{error}</p>}
      <div className="flex gap-3 text-xs">
        <button onClick={post} disabled={!choice.groupId || posting} className="text-amber-500 hover:text-amber-400 disabled:text-zinc-600">
          {posting ? "Posting…" : `Post Version ${work.currentVersion.number}`}
        </button>
        <button onClick={() => { setOpen(false); setChoice(noPost) }} className="text-zinc-500 hover:text-zinc-300">
          Cancel
        </button>
      </div>
    </div>
  )
}
