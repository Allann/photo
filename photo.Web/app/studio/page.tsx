import Link from "next/link"
import { redirect } from "next/navigation"
import { requireSession } from "@/lib/require-session"
import { signInPath } from "@/lib/sign-in"
import { serverApi } from "@/lib/api/server"
import { AuthHeader } from "@/components/layout/auth-header"
import { WorkCard } from "@/components/work-card"
import { PostWorkPanel } from "@/components/post-work-panel"
import { ExhibitToggle } from "@/components/exhibit-toggle"
import { GalleryOrder } from "@/components/gallery-order"
import { SeriesManager } from "@/components/series-manager"
import { LapseNotice } from "@/components/lapse-notice"
import type { Group, LapseStatus, MemberProfile, Series, Work } from "@/lib/types"

// The Studio is private: only the signed-in owner's Works are ever listed here.
export default async function StudioPage() {
  await requireSession("/studio")

  const works = await serverApi<Work[]>("/works/mine")
  if (!works) redirect(signInPath("/studio"))
  const groups = (await serverApi<Group[]>("/members/me/groups")) ?? []
  const me = await serverApi<MemberProfile>("/members/me")
  const series = (await serverApi<Series[]>("/members/me/series")) ?? []
  const lapse = await serverApi<LapseStatus>("/members/me/gallery/lapse")
  const exhibited = works.filter(w => w.exhibited)
  const limit = me?.exhibitLimit ?? null
  const limitReached = limit !== null && exhibited.length >= limit

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex items-center justify-between mb-8">
          <div>
            <h1 className="text-lg font-medium text-zinc-100">Studio</h1>
            <p className="text-sm text-zinc-500 mt-1">
              {works.length} {works.length === 1 ? "Work" : "Works"} · only you can see this page
            </p>
            {limit !== null && (
              <p data-testid="exhibit-counter" className="text-sm text-zinc-400 mt-1">
                {exhibited.length} of {limit} Exhibits used
              </p>
            )}
            {me && (
              <Link href={`/gallery/${me.id}`} className="text-xs text-zinc-500 hover:text-zinc-300">
                View your Member Gallery →
              </Link>
            )}
          </div>
          <Link href="/studio/share" className="text-sm text-amber-500 hover:text-amber-400 transition-colors">
            + Share a photo
          </Link>
        </div>

        {lapse && <LapseNotice status={lapse} exhibited={exhibited} />}

        <GalleryOrder works={exhibited} />

        <SeriesManager
          series={series}
          exhibited={exhibited}
          isPaidTier={me?.tier === "Paid"}
          hidden={lapse?.state === "lapsed"}
        />

        {works.length === 0 ? (
          <p className="text-sm text-zinc-500 py-24 text-center">
            No Works yet. <Link href="/studio/share" className="text-amber-500">Share your first photo.</Link>
          </p>
        ) : (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
            {works.map(work => (
              <WorkCard key={work.id} work={work}>
                <ExhibitToggle work={work} limitReached={limitReached} />
                <PostWorkPanel work={work} groups={groups} />
              </WorkCard>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}
