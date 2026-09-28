"use client"
import { Heart } from "lucide-react"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { setAppreciation } from "@/lib/actions/works"

interface Props {
  postId: string
  count: number
  appreciated: boolean
}

/** Gives or revokes the signed-in Member's Appreciation on a Post. */
export function AppreciateButton({ postId, count, appreciated }: Props) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function toggle() {
    setError(null)
    startTransition(async () => {
      const result = await setAppreciation(postId, !appreciated)
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  return (
    <div>
      <button
        type="button"
        onClick={toggle}
        disabled={pending}
        aria-pressed={appreciated}
        className={`flex items-center gap-1.5 text-sm transition-colors ${appreciated ? "text-amber-500" : "text-zinc-400 hover:text-amber-500"}`}
      >
        <Heart className="w-4 h-4" fill={appreciated ? "currentColor" : "none"} />
        <span>{appreciated ? "Appreciated" : "Appreciate"}</span>
        <span className="text-zinc-500">· {count}</span>
      </button>
      {error && <p className="mt-1 text-xs text-red-400">{error}</p>}
    </div>
  )
}
