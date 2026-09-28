"use client"
import Link from "next/link"
import { useState } from "react"
import { PaidTierPrompt } from "@/components/paid-tier-prompt"
import type { FollowUpThread } from "@/lib/types"

interface Props {
  thread: FollowUpThread
  currentPostId: string
  ownerAlias: string
  viewerIsGuest: boolean
}

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })
}

/**
 * The Post's links to the other Versions of its Work in this Group. Versions the viewer cannot open
 * show a lock and open the Paid Tier prompt; removed ones say so in place of a link.
 */
export function FollowUpLinks({ thread, currentPostId, ownerAlias, viewerIsGuest }: Props) {
  const [gatedVersion, setGatedVersion] = useState<number | null>(null)
  const others = thread.posts.filter(p => p.postId !== currentPostId)
  const current = thread.posts.find(p => p.postId === currentPostId)
  const latest = thread.posts.find(p => p.postId === thread.latestPostId)
  const showCriticBanner =
    !thread.seesProgression && current?.critiquedByViewer && currentPostId !== thread.latestPostId && latest

  if (others.length === 0) return null

  return (
    <div className="space-y-3">
      {showCriticBanner && (
        <div className="border border-amber-500/40 bg-amber-500/5 px-4 py-2 text-sm text-zinc-300 flex flex-wrap justify-between gap-2">
          <span>You critiqued this version.</span>
          <Link href={`/post/${thread.latestPostId}`} className="text-amber-500 hover:text-amber-400 whitespace-nowrap">
            See how it turned out: v{latest.versionNumber} →
          </Link>
        </div>
      )}

      <p className="text-sm text-zinc-400" aria-label="Other Versions">
        Other Versions:{" "}
        {others.map((p, i) => (
          <span key={p.postId ?? `removed-${p.versionNumber}`}>
            {i > 0 && ", "}
            {p.removed ? (
              <span className="italic text-zinc-600">v{p.versionNumber} (removed by owner)</span>
            ) : p.canOpen ? (
              <Link href={`/post/${p.postId}`} className="text-amber-500 hover:text-amber-400">
                v{p.versionNumber}
                {p.postedAt && ` · ${formatDate(p.postedAt)}`}
                {p.postId === thread.latestPostId && " (latest)"}
                {p.critiquedByViewer && !thread.seesProgression && " (you critiqued)"}
              </Link>
            ) : (
              <button
                type="button"
                onClick={() => setGatedVersion(p.versionNumber)}
                className="text-amber-500 hover:text-amber-400"
                aria-label={`Version ${p.versionNumber} (Paid Tier)`}
              >
                v{p.versionNumber}
                {p.postedAt && ` · ${formatDate(p.postedAt)}`} <span aria-hidden>🔒</span>
              </button>
            )}
          </span>
        ))}
      </p>

      {gatedVersion !== null && (
        <PaidTierPrompt
          versionNumber={gatedVersion}
          versionCount={thread.posts.length}
          ownerAlias={ownerAlias}
          viewerIsGuest={viewerIsGuest}
          onClose={() => setGatedVersion(null)}
        />
      )}
    </div>
  )
}
