// PROTOTYPE — throwaway route. Four variants of Follow-up links on a Post page, switchable via
// ?variant=A|B|C|D|E (E = the chosen combination; ?viewer=guest|free|critic|paid|owner). ?post=p1|p2|p3 picks which Post you are viewing; ?removed=1 simulates the owner
// having deleted v1 (grilling Q9). Stub data only; no API calls. Delete once a variant is chosen.
import { Suspense } from "react"
import Link from "next/link"
import { PublicHeader } from "@/components/layout/public-header"
import { PrototypeSwitcher } from "@/components/prototype-switcher"
import { findPost, posts } from "./data"
import { VariantA, VariantB, VariantC, VariantD } from "./variants"
import { VariantCombined, type Viewer } from "./combined"

const variants = [
  { key: "E", name: "Combined (by viewer tier)" },
  { key: "A", name: "Sub-heading links" },
  { key: "B", name: "Filmstrip + score deltas" },
  { key: "C", name: "Timeline rail" },
  { key: "D", name: "Before/after compare" },
]

export default async function FollowUpPrototypePage({
  searchParams,
}: {
  searchParams: Promise<{ variant?: string; post?: string; removed?: string; viewer?: string }>
}) {
  const { variant = "E", post: postId, removed, viewer: viewerParam } = await searchParams
  const viewer: Viewer = (["guest", "free", "critic", "paid", "owner"] as const).find(v => v === viewerParam) ?? "paid"
  const v1Removed = removed === "1"
  const thread = posts.map(p => ({ ...p, removed: v1Removed && p.id === "p1" }))
  const post = findPost(v1Removed && postId === "p1" ? "p2" : postId)

  const query = (overrides: Record<string, string | undefined>) => {
    const params = new URLSearchParams()
    const merged = { variant, post: post.id, removed: v1Removed ? "1" : undefined, viewer, ...overrides }
    for (const [k, val] of Object.entries(merged)) if (val) params.set(k, val)
    return `/prototype/follow-up?${params.toString()}`
  }
  const hrefFor = (id: string) => query({ post: id })

  const hrefs = Object.fromEntries(thread.map(p => [p.id, hrefFor(p.id)]))
  const props = { post, thread, hrefs }

  return (
    <div className="min-h-screen bg-zinc-950 pb-24">
      <PublicHeader />

      {/* Prototype state panel — not part of the design being evaluated */}
      <div className="bg-white text-black text-xs px-4 py-1.5 flex flex-wrap gap-x-4 gap-y-1 items-center">
        <strong>PROTOTYPE</strong>
        <span>
          Viewing: v{post.versionNumber} ({post.versionNumber === 1 ? "original Post" : "Follow-up"})
        </span>
        <span className="flex gap-2">
          {thread.map(p => (
            <Link key={p.id} href={hrefFor(p.id)} className={p.id === post.id ? "font-bold underline" : "underline"}>
              v{p.versionNumber}
            </Link>
          ))}
        </span>
        <Link href={query({ removed: v1Removed ? undefined : "1" })} className="underline">
          {v1Removed ? "Restore v1" : "Simulate: owner deleted v1"}
        </Link>
        {variant === "E" && (
          <span className="flex gap-2">
            Viewer:
            {(["guest", "free", "critic", "paid", "owner"] as const).map(v => (
              <Link key={v} href={query({ viewer: v })} className={v === viewer ? "font-bold underline" : "underline"}>
                {v}
              </Link>
            ))}
          </span>
        )}
      </div>

      {variant === "E" && <VariantCombined key={`${viewer}-${post.id}-${v1Removed}`} {...props} viewer={viewer} />}
      {variant === "A" && <VariantA {...props} />}
      {variant === "B" && <VariantB {...props} />}
      {variant === "C" && <VariantC {...props} />}
      {variant === "D" && <VariantD {...props} />}

      <Suspense>
        <PrototypeSwitcher variants={variants} current={variant} />
      </Suspense>
    </div>
  )
}
