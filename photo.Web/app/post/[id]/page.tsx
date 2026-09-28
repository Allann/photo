import Image from "next/image"
import Link from "next/link"
import { notFound } from "next/navigation"
import { auth } from "@/lib/auth"
import { serverApi } from "@/lib/api/server"
import { PublicHeader } from "@/components/layout/public-header"
import { ExifDisplay } from "@/components/exif-display"
import { DeletePostButton } from "@/components/delete-post-button"
import { AppreciateButton } from "@/components/appreciate-button"
import { CritiquePanel } from "@/components/critique-panel"
import { CritiqueAggregatePanel, CritiqueList } from "@/components/critique-summary"
import { getImageSrc } from "@/lib/image"
import type { Critique, CritiqueAggregate, CritiqueCriterion, Post } from "@/lib/types"

export default async function PostPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params
  const session = await auth()
  // Guests get 404 for a Post without Owner Approval, same as a missing one.
  const post = await serverApi<Post>(`/posts/${id}`)
  if (!post) notFound()

  const isAuthor = session?.user?.id === post.memberId
  const showCritique = post.critiqueRequested || post.critiqueCount > 0
  const [aggregate, critiques] = showCritique
    ? await Promise.all([
        serverApi<CritiqueAggregate>(`/posts/${id}/critiques/aggregate`),
        serverApi<Critique[]>(`/posts/${id}/critiques`),
      ])
    : [null, null]
  const canCritique =
    !!session && !isAuthor && post.critiqueRequested && !critiques?.some(c => c.criticId === session.user?.id)
  const criteria = canCritique ? await serverApi<CritiqueCriterion[]>("/critique-criteria") : null

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-4xl mx-auto px-4 py-8 space-y-4">
        <div className="relative w-full bg-zinc-900" style={{ aspectRatio: "3/2" }}>
          <Image
            src={getImageSrc(session ? post.masterId : post.thumbnailId)}
            alt={`Photo by ${post.memberAlias}`}
            fill
            className="object-contain"
            unoptimized
            priority
          />
        </div>

        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="space-y-1">
            <p className="text-sm text-zinc-300">
              <Link href={`/gallery/${post.memberId}`} className="text-zinc-100 hover:text-amber-500">
                {post.memberAlias}
              </Link>
              <span className="text-zinc-500"> in </span>
              <Link href={`/groups/${post.groupId}`} className="text-zinc-100 hover:text-amber-500">
                {post.groupName}
              </Link>
            </p>
            <p className="text-xs text-zinc-500">
              Version {post.versionNumber} · Posted{" "}
              {new Date(post.postedAt).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })}
            </p>
          </div>
          <div className="flex flex-wrap gap-2 text-xs">
            {post.critiqueRequested && (
              <span className="px-2 py-0.5 rounded-full bg-amber-500/15 text-amber-400">Critique requested</span>
            )}
            <span className="px-2 py-0.5 rounded-full bg-zinc-800 text-zinc-300">
              {post.ownerApproved ? "Visible to guests" : "Members only"}
            </span>
          </div>
        </div>

        {session ? (
          <AppreciateButton postId={post.id} count={post.appreciationCount} appreciated={post.appreciatedByViewer} />
        ) : (
          <p className="text-sm text-zinc-500">
            {post.appreciationCount} {post.appreciationCount === 1 ? "Appreciation" : "Appreciations"}
          </p>
        )}

        {post.exif && <ExifDisplay exif={post.exif} />}

        {post.versionNote && (
          <div>
            <p className="text-xs uppercase tracking-wider text-zinc-500 mb-1">Version Note</p>
            <p className="text-sm text-zinc-300 whitespace-pre-line">{post.versionNote}</p>
          </div>
        )}

        {post.shootingContext && (
          <div>
            <p className="text-xs uppercase tracking-wider text-zinc-500 mb-1">Shooting context</p>
            <p className="text-sm text-zinc-300 whitespace-pre-line">{post.shootingContext}</p>
          </div>
        )}

        {showCritique && (
          <section className="pt-4 border-t border-zinc-800 space-y-6">
            <h2 className="text-sm font-medium text-zinc-100">Critique</h2>
            {aggregate && <CritiqueAggregatePanel aggregate={aggregate} />}
            {critiques && <CritiqueList critiques={critiques} />}
            {criteria && criteria.length > 0 && (
              <div className="space-y-3">
                <h3 className="text-sm text-zinc-200">Your Critique</h3>
                <CritiquePanel postId={post.id} criteria={criteria} />
              </div>
            )}
            {!session && post.critiqueRequested && (
              <p className="text-xs text-zinc-500">Sign in to Critique this Post.</p>
            )}
          </section>
        )}

        {isAuthor && <DeletePostButton postId={post.id} groupId={post.groupId} />}
      </div>
    </div>
  )
}
