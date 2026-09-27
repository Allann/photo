"use client"
import Image from "next/image"
import { useRouter } from "next/navigation"
import { useState, useTransition } from "react"
import { reorderGallery } from "@/lib/actions/works"
import { getImageSrc } from "@/lib/image"
import type { Work } from "@/lib/types"

/** The owner's gallery order for their Exhibited Works. */
export function GalleryOrder({ works }: { works: Work[] }) {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()
  const ordered = [...works].sort((a, b) => (a.galleryPosition ?? 0) - (b.galleryPosition ?? 0))

  function move(index: number, delta: -1 | 1) {
    const next = ordered.map(w => w.id)
    const [item] = next.splice(index, 1)
    next.splice(index + delta, 0, item)
    setError(null)
    startTransition(async () => {
      const result = await reorderGallery(next)
      if (result.ok) router.refresh()
      else setError(result.error)
    })
  }

  if (ordered.length === 0) return null

  return (
    <section aria-labelledby="gallery-order-heading" className="mb-10">
      <h2 id="gallery-order-heading" className="text-sm font-medium text-zinc-300 mb-3">Gallery order</h2>
      <ol className="flex gap-3 overflow-x-auto pb-2">
        {ordered.map((work, i) => (
          <li key={work.id} className="shrink-0 w-32 bg-zinc-900 border border-zinc-800">
            <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
              <Image src={getImageSrc(work.currentVersion.thumbnailId)} alt="" fill className="object-cover" unoptimized />
            </div>
            <div className="flex items-center justify-between px-2 py-1 text-xs text-zinc-500">
              <button type="button" aria-label={`Move Work ${i + 1} earlier`} disabled={pending || i === 0} onClick={() => move(i, -1)} className="hover:text-zinc-200 disabled:opacity-30">
                ←
              </button>
              <span>{i + 1}</span>
              <button type="button" aria-label={`Move Work ${i + 1} later`} disabled={pending || i === ordered.length - 1} onClick={() => move(i, 1)} className="hover:text-zinc-200 disabled:opacity-30">
                →
              </button>
            </div>
          </li>
        ))}
      </ol>
      {error && <p className="text-xs text-red-400">{error}</p>}
    </section>
  )
}
