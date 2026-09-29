"use client"
import { useSession } from "next-auth/react"
import { useRouter } from "next/navigation"
import { signInPath } from "@/lib/sign-in"
import { useEffect } from "react"
import Link from "next/link"
import { useDashboardFeed } from "@/lib/api/posts"
import { GalleryGrid } from "@/components/gallery-grid"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

export default function DashboardPage() {
  const { data: session, status } = useSession()
  const router = useRouter()

  useEffect(() => {
    if (status === "unauthenticated" || session?.error) {
      router.replace(signInPath("/dashboard"))
    }
  }, [status, session?.error, router])

  const { data: posts = [], isLoading } = useDashboardFeed(session?.accessToken ?? "")

  function getPostImageSrc(post: Post) {
    return getImageSrc(post.masterId)
  }

  if (status === "loading") {
    return null
  }

  return (
    <div className="max-w-6xl mx-auto px-4 py-8">
      <div className="flex items-center justify-between mb-8">
        <h1 className="text-base font-medium text-zinc-100">Feed</h1>
        <Link
          href="/studio/share"
          className="text-sm text-amber-500 hover:text-amber-400 transition-colors"
        >
          + Share a photo
        </Link>
      </div>
      <GalleryGrid
        posts={posts}
        getImageSrc={getPostImageSrc}
        isLoading={isLoading}
        emptyMessage="No posts yet. Join a group and upload your first photo."
      />
    </div>
  )
}
