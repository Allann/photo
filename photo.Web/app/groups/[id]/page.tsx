"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import Link from "next/link"
import { usePosts } from "@/lib/api/posts"
import { useGroup, useMembership } from "@/lib/api/groups"
import { GalleryGrid } from "@/components/gallery-grid"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

export default function GroupPage() {
  const { id } = useParams<{ id: string }>()
  const { data: session, status } = useSession()
  const accessToken = session?.accessToken ?? ""
  const { data: group } = useGroup(id, accessToken || undefined)
  const { data: posts = [], isLoading } = usePosts(id, accessToken || undefined, status !== "loading")
  const { join, leave } = useMembership(id, accessToken)

  // Guests are served Thumbnails only; the API also filters to Owner Approved Posts for them.
  function getPostImageSrc(post: Post) {
    return getImageSrc(session ? post.masterId : post.thumbnailId)
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <header className="border-b border-zinc-800 bg-zinc-950">
        <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
          <Link href={session ? "/dashboard" : "/"} className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
            TALOVYN
          </Link>
          {!session && (
            <Link href="/api/auth/signin" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
              Sign in
            </Link>
          )}
        </div>
      </header>
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex flex-wrap items-start justify-between gap-4 mb-8">
          <div>
            <h1 className="text-lg font-medium text-zinc-100">{group?.name ?? " "}</h1>
            {group && (
              <p className="text-sm text-zinc-500 mt-1">
                {group.taxonomyPath} · {group.memberCount} {group.memberCount === 1 ? "member" : "members"}
                {group.status !== "Active" && ` · ${group.status}`}
              </p>
            )}
          </div>
          {session && group && (
            <div className="flex items-center gap-4">
              {group.isMember ? (
                <>
                  {group.status === "Active" && (
                    <Link href={`/studio/share?group=${id}`} className="text-sm text-amber-500 hover:text-amber-400 transition-colors">
                      + Post a photo
                    </Link>
                  )}
                  <button
                    onClick={() => leave.mutate()}
                    disabled={leave.isPending}
                    className="text-sm text-zinc-500 hover:text-zinc-300 transition-colors"
                  >
                    Leave group
                  </button>
                </>
              ) : group.status !== "Archived" && (
                <button
                  onClick={() => join.mutate()}
                  disabled={join.isPending}
                  className="text-sm bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium px-3 py-1.5"
                >
                  Join group
                </button>
              )}
            </div>
          )}
        </div>
        <GalleryGrid
          posts={posts}
          getImageSrc={getPostImageSrc}
          isLoading={isLoading}
          emptyMessage="No posts in this group yet."
        />
      </div>
    </div>
  )
}
