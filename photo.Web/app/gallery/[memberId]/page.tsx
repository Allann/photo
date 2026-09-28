"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import { useEffect, useState } from "react"
import Image from "next/image"
import { useGallery, useGallerySeries } from "@/lib/api/gallery"
import { ExifDisplay } from "@/components/exif-display"
import { SiteHeader } from "@/components/layout/site-header"
import { Skeleton } from "@/components/ui/skeleton"
import { getImageSrc } from "@/lib/image"
import type { GalleryWork } from "@/lib/types"

export default function MemberGalleryPage() {
  const { memberId } = useParams<{ memberId: string }>()
  const { data: session, status } = useSession()
  // Wait for the session so signed-in Members are served full resolution from the first request.
  const { data: gallery, isLoading } = useGallery(memberId, session?.accessToken, status !== "loading")
  const { data: series } = useGallerySeries(memberId, session?.accessToken, status !== "loading")
  const [selected, setSelected] = useState<GalleryWork | null>(null)

  useEffect(() => {
    if (!selected) return
    const close = (e: KeyboardEvent) => e.key === "Escape" && setSelected(null)
    window.addEventListener("keydown", close)
    return () => window.removeEventListener("keydown", close)
  }, [selected])

  const works = gallery?.works ?? []

  return (
    <div className="min-h-screen bg-zinc-950">
      <SiteHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="mb-8">
          <h1 className="text-lg font-medium text-zinc-100">{gallery ? `${gallery.alias}’s Gallery` : "Gallery"}</h1>
          <p className="text-sm text-zinc-500 mt-1">
            {gallery ? `${gallery.exhibitedCount} ${gallery.exhibitedCount === 1 ? "Work" : "Works"}` : " "}
          </p>
        </div>

        {(series ?? []).filter(s => s.works.length > 0).map(s => (
          <section key={s.id} aria-label={`Series ${s.name}`} className="mb-10">
            <h2 className="text-sm font-medium text-zinc-100">{s.name}</h2>
            {s.description && <p className="text-sm text-zinc-500 mt-1 max-w-2xl">{s.description}</p>}
            <ol className="mt-3 flex gap-3 overflow-x-auto pb-2">
              {s.works.map((work, i) => (
                <li key={work.workId} className="shrink-0 w-56">
                  <button
                    type="button"
                    onClick={() => setSelected(work)}
                    aria-label={`Open ${s.name} Work ${i + 1}`}
                    className="relative block w-full overflow-hidden bg-zinc-900 focus:outline-none focus-visible:ring-2 focus-visible:ring-amber-500"
                    style={{ aspectRatio: "4/3" }}
                  >
                    <Image src={getImageSrc(work.imageId, { gallery: true })} alt="" fill className="object-cover" sizes="14rem" unoptimized />
                  </button>
                </li>
              ))}
            </ol>
          </section>
        ))}

        {isLoading || status === "loading" ? (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
            {Array.from({ length: 6 }).map((_, i) => (
              <Skeleton key={i} className="w-full bg-zinc-900" style={{ aspectRatio: "4/3" }} />
            ))}
          </div>
        ) : works.length === 0 ? (
          <p className="text-sm text-zinc-500 py-24 text-center">No Works exhibited yet.</p>
        ) : (
          <ul className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
            {works.map(work => (
              <li key={work.workId}>
                <button
                  type="button"
                  onClick={() => setSelected(work)}
                  aria-label={`Open Work ${work.position}`}
                  className="relative block w-full overflow-hidden bg-zinc-900 focus:outline-none focus-visible:ring-2 focus-visible:ring-amber-500"
                  style={{ aspectRatio: "4/3" }}
                >
                  <Image
                    src={getImageSrc(work.imageId, { gallery: true })}
                    alt=""
                    fill
                    className="object-cover"
                    sizes="(max-width: 768px) 100vw, 33vw"
                    unoptimized
                  />
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>

      {selected && (
        <div className="fixed inset-0 bg-black/90 z-50 flex items-center justify-center p-4" onClick={() => setSelected(null)}>
          <div
            role="dialog"
            aria-modal="true"
            aria-label="Exhibited Work"
            className="bg-zinc-900 max-w-3xl w-full p-4 space-y-3"
            onClick={e => e.stopPropagation()}
          >
            <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
              <Image src={getImageSrc(selected.imageId, { gallery: true })} alt="" fill className="object-contain" unoptimized />
            </div>
            <ExifDisplay exif={selected.exif} />
            {selected.shootingContext && (
              <p className="text-sm text-zinc-400 whitespace-pre-line">{selected.shootingContext}</p>
            )}
            <button type="button" onClick={() => setSelected(null)} className="text-xs text-zinc-500 hover:text-zinc-300">
              Close
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
