import Image from "next/image"
import Link from "next/link"
import { notFound } from "next/navigation"
import { auth } from "@/lib/auth"
import { serverApi, serverApiWithGate } from "@/lib/api/server"
import { PublicHeader } from "@/components/layout/public-header"
import { ExifDisplay } from "@/components/exif-display"
import { DeletePostButton } from "@/components/delete-post-button"
import { AppreciateButton } from "@/components/appreciate-button"
import { CritiquePanel } from "@/components/critique-panel"
import { CritiqueAggregatePanel, CritiqueList } from "@/components/critique-summary"
import { FollowUpLinks } from "@/components/follow-up-links"
import { ModeratePost, RemoveCritiqueButton, ReportButton } from "@/components/moderation"
import { CompareView } from "@/components/compare-view"
import { ProgressionPanel } from "@/components/progression-panel"
import { compareTargets } from "@/lib/follow-up"
import { getImageSrc } from "@/lib/image"
import type { Critique, CritiqueAggregate, CritiqueCriterion, FollowUpThread, Group, PaidTierRequired, Post } from "@/lib/types"

export default async function PostPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params
  const session = await auth()
  // Guests get 404 for a Post without Owner Approval, same as a missing one. A Free Tier Member opening an
  // earlier Post of a Follow-up gets 403 with the latest Post to point them at.
  const { data: post, gate } = await serverApiWithGate<Post, PaidTierRequired>(`/posts/${id}`)
  if (gate) return <PaidTierGate latestPostId={gate.latestPostId} />
  if (!post) notFound()

  const thread = await serverApi<FollowUpThread>(`/posts/${id}/follow-ups`)
  const canModerate = session ? (await serverApi<Group>(`/groups/${post.groupId}`))?.canModerate === true : false
  const currentEntry = thread?.posts.find(p => p.postId === post.id)
  // Before/after compare is part of the Paid progression view, shown on the latest Post only.
  const compare = thread?.seesProgression ? compareTargets(thread, post.id) : null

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
        {compare && currentEntry ? (
          <CompareView current={currentEntry} {...compare} />
        ) : (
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
        )}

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

        {thread &&
          (thread.seesProgression ? (
            <ProgressionPanel thread={thread} currentPostId={post.id} />
          ) : (
            <FollowUpLinks thread={thread} currentPostId={post.id} ownerAlias={post.memberAlias} viewerIsGuest={!session} />
          ))}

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
            {critiques && (
              <CritiqueList
                critiques={critiques}
                actions={c =>
                  session && (
                    <div className="flex gap-4">
                      {c.criticId !== session.user?.id && <ReportButton target={{ critiqueId: c.id }} label="Report Critique" />}
                      {canModerate && <RemoveCritiqueButton groupId={post.groupId} postId={post.id} critiqueId={c.id} />}
                    </div>
                  )
                }
              />
            )}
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

        {canModerate && <ModeratePost groupId={post.groupId} postId={post.id} pinned={post.pinned} />}
        {session && !isAuthor && <ReportButton target={{ postId: post.id }} label="Report this Post" />}

        {isAuthor && <DeletePostButton postId={post.id} groupId={post.groupId} />}
      </div>
    </div>
  )
}

function PaidTierGate({ latestPostId }: { latestPostId: string }) {
  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-md mx-auto px-4 py-24 text-center space-y-4">
        <p className="text-xs uppercase tracking-wider text-amber-500">Paid Tier</p>
        <h1 className="text-lg font-medium text-zinc-100">This is an earlier Version</h1>
        <p className="text-sm text-zinc-400">
          The owner has Posted a later Version to this Group. Paid Tier Members can step through every Version and
          see how the Work progressed.
        </p>
        <div className="flex justify-center gap-4 text-sm">
          <Link href={`/post/${latestPostId}`} className="text-amber-500 hover:text-amber-400">
            See the latest Version →
          </Link>
          <Link href="/account" className="text-zinc-400 hover:text-zinc-200">
            Upgrade to Paid Tier
          </Link>
        </div>
      </div>
    </div>
  )
}
