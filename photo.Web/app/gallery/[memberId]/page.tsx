"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import { useState } from "react"
import Image from "next/image"
import { useGallery } from "@/lib/api/gallery"
import { GalleryGrid } from "@/components/gallery-grid"
import { ExifDisplay } from "@/components/exif-display"
import { PublicHeader } from "@/components/layout/public-header"
import { getImageSrc } from "@/lib/image"
import type { GalleryPost, Post } from "@/lib/types"

export default function MemberGalleryPage() {
  const { memberId } = useParams<{ memberId: string }>()
  const { data: session } = useSession()
  const { data: posts = [], isLoading } = useGallery(memberId)
  const [selected, setSelected] = useState<GalleryPost | null>(null)

  const visible = session ? posts : posts.filter(p => p.ownerApproved)

  function getPostImageSrc(post: Post) {
    return getImageSrc(session ? post.masterId : post.thumbnailId)
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="mb-8">
          <h1 className="text-lg font-medium text-zinc-100">Gallery</h1>
          <p className="text-sm text-zinc-500 mt-1">{visible.length} photos</p>
        </div>

        <GalleryGrid
          posts={visible}
          getImageSrc={getPostImageSrc}
          isLoading={isLoading}
          emptyMessage="No photos in this gallery yet."
          onPhotoClick={post => setSelected(post as GalleryPost)}
        />
      </div>

      {selected && (
        <div
          className="fixed inset-0 bg-black/90 z-50 flex items-center justify-center p-4"
          onClick={() => setSelected(null)}
        >
          <div
            className="bg-zinc-900 max-w-2xl w-full p-4"
            onClick={e => e.stopPropagation()}
          >
            <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
              <Image
                src={getPostImageSrc(selected)}
                alt={`Photo by ${selected.memberAlias}`}
                fill
                className="object-contain"
                unoptimized
              />
            </div>
            {selected.exif && (
              <div className="mt-3">
                <ExifDisplay exif={selected.exif} />
              </div>
            )}
            {selected.shootingContext && (
              <p className="mt-2 text-sm text-zinc-400">{selected.shootingContext}</p>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
