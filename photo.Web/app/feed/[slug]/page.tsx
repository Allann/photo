"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import { useState } from "react"
import { GalleryGrid } from "@/components/gallery-grid"
import { SiteHeader } from "@/components/layout/site-header"
import { useTaxonomyFeed } from "@/lib/api/posts"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

// Posts roll up the taxonomy: a Post in an Ipswich club also appears under SE Qld, Queensland and Australia.
export default function TaxonomyFeedPage() {
  const { slug } = useParams<{ slug: string }>()
  const { data: session, status } = useSession()
  const [page, setPage] = useState(1)
  const { data: feed, isLoading } = useTaxonomyFeed(slug, page, session?.accessToken, status !== "loading")

  const pages = feed ? Math.max(1, Math.ceil(feed.total / feed.pageSize)) : 1
  const imageFor = (post: Post) => getImageSrc(session ? post.masterId : post.thumbnailId)

  return (
    <div className="min-h-screen bg-zinc-950">
      <SiteHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="mb-8">
          <h1 className="text-lg font-medium text-zinc-100">{feed?.name ?? " "}</h1>
          <p className="text-sm text-zinc-500 mt-1">
            {feed ? `${feed.total} ${feed.total === 1 ? "Post" : "Posts"} from Groups here and everywhere within it` : " "}
          </p>
        </div>

        <GalleryGrid
          posts={feed?.posts ?? []}
          getImageSrc={imageFor}
          isLoading={isLoading || status === "loading"}
          emptyMessage="No Posts here yet."
        />

        {pages > 1 && (
          <nav aria-label="Pages" className="mt-8 flex items-center justify-center gap-4 text-sm">
            <button type="button" disabled={page <= 1} onClick={() => setPage(p => p - 1)} className="text-amber-500 disabled:text-zinc-700">
              ← Newer
            </button>
            <span className="text-zinc-500">Page {page} of {pages}</span>
            <button type="button" disabled={page >= pages} onClick={() => setPage(p => p + 1)} className="text-amber-500 disabled:text-zinc-700">
              Older →
            </button>
          </nav>
        )}
      </div>
    </div>
  )
}
