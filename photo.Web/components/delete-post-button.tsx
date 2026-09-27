"use client"
import { useRouter } from "next/navigation"
import { useState } from "react"
import { deletePost } from "@/lib/actions/works"

export function DeletePostButton({ postId, groupId }: { postId: string; groupId: string }) {
  const router = useRouter()
  const [confirming, setConfirming] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function remove() {
    const result = await deletePost(postId)
    if (result.ok) router.push(`/groups/${groupId}`)
    else setError(result.error)
  }

  return (
    <div className="pt-4 border-t border-zinc-800 text-sm">
      {confirming ? (
        <span className="flex items-center gap-4">
          <span className="text-zinc-400">Remove this Post from the Group? The Work stays in your Studio.</span>
          <button onClick={remove} className="text-red-400 hover:text-red-300">Delete Post</button>
          <button onClick={() => setConfirming(false)} className="text-zinc-500 hover:text-zinc-300">Cancel</button>
        </span>
      ) : (
        <button onClick={() => setConfirming(true)} className="text-zinc-500 hover:text-red-400">
          Delete Post
        </button>
      )}
      {error && <p className="mt-2 text-xs text-red-400">{error}</p>}
    </div>
  )
}
