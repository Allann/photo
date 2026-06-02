"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import Link from "next/link"
import { usePosts } from "@/lib/api/posts"
import { useAppreciation } from "@/lib/api/appreciation"
import { GalleryGrid } from "@/components/gallery-grid"
import { PublicHeader } from "@/components/layout/public-header"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

function AppreciateWrapper({ post, groupSlug }: { post: Post; groupSlug: string }) {
  const { data: session } = useSession()
  const { mutate } = useAppreciation(post.id, ["posts", groupSlug])

  return (
    <button
      onClick={() => {
        if (!session?.accessToken) {
          window.location.href = "/api/auth/signin"
          return
        }
        mutate(session.accessToken)
      }}
      aria-label="Appreciate"
      className="text-zinc-500 hover:text-amber-500 transition-colors"
    />
  )
}

export default function GroupPage() {
  const { slug } = useParams<{ slug: string }>()
  const { data: session } = useSession()
  const { data: posts = [], isLoading } = usePosts(slug)

  const visible = session ? posts : posts.filter(p => p.ownerApproved)

  function getPostImageSrc(post: Post) {
    return getImageSrc(session ? post.masterId : post.thumbnailId)
  }

  function handleAppreciate(postId: string) {
    if (!session?.accessToken) {
      window.location.href = "/api/auth/signin"
    }
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex items-center justify-between mb-8">
          <h1 className="text-lg font-medium text-zinc-100 capitalize">{slug.replace(/-/g, " ")}</h1>
          {session && (
            <Link
              href={`/post/new?group=${slug}`}
              className="text-sm text-amber-500 hover:text-amber-400 transition-colors"
            >
              + Upload to this group
            </Link>
          )}
        </div>
        <GalleryGrid
          posts={visible}
          getImageSrc={getPostImageSrc}
          onAppreciate={handleAppreciate}
          isLoading={isLoading}
          emptyMessage="No posts in this group yet."
        />
      </div>
    </div>
  )
}
