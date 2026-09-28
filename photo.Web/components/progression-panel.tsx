"use client"
import Image from "next/image"
import Link from "next/link"
import { useState } from "react"
import { previousPost } from "@/lib/follow-up"
import { getImageSrc } from "@/lib/image"
import type { FollowUpThread } from "@/lib/types"

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })
}

/**
 * The Work's progression in this Group, for the owner and Paid Tier Members: a filmstrip of every Post,
 * score changes since the previous Post, and a timeline on request. Free Tier and guests never see it.
 */
export function ProgressionPanel({ thread, currentPostId }: { thread: FollowUpThread; currentPostId: string }) {
  const [showTimeline, setShowTimeline] = useState(false)
  if (!thread.seesProgression || thread.posts.length < 2) return null

  const current = thread.posts.find(p => p.postId === currentPostId)
  const previous = previousPost(thread, currentPostId)

  return (
    <div className="space-y-4">
      <nav aria-label="Versions in this Group" className="flex gap-2 overflow-x-auto pb-1">
        {thread.posts.map(p =>
          p.removed || !p.postId ? (
            <div
              key={`removed-${p.versionNumber}`}
              className="w-28 shrink-0 border border-dashed border-zinc-800 flex items-center justify-center text-[11px] text-zinc-600 text-center p-2"
              style={{ aspectRatio: "3/2" }}
            >
              v{p.versionNumber} removed by owner
            </div>
          ) : (
            <Link
              key={p.postId}
              href={`/post/${p.postId}`}
              aria-current={p.postId === currentPostId ? "page" : undefined}
              className={`w-28 shrink-0 block border ${p.postId === currentPostId ? "border-amber-500" : "border-zinc-800 hover:border-zinc-600"}`}
            >
              <div className="relative w-full" style={{ aspectRatio: "3/2" }}>
                {p.thumbnailId && (
                  <Image src={getImageSrc(p.thumbnailId)} alt="" fill className="object-cover" sizes="7rem" unoptimized />
                )}
              </div>
              <div className="px-1.5 py-1 text-[11px] text-zinc-400 flex justify-between gap-1">
                <span className={p.postId === currentPostId ? "text-amber-500" : ""}>
                  v{p.versionNumber}
                  {p.postId === thread.latestPostId && " · latest"}
                </span>
                {p.postedAt && <span>{formatDate(p.postedAt)}</span>}
              </div>
            </Link>
          )
        )}
      </nav>

      <section aria-label="Score changes" className="border border-zinc-800 bg-zinc-900/50 p-4">
        <div className="flex items-center justify-between mb-2">
          <p className="text-xs uppercase tracking-wider text-zinc-500">
            {previous ? `Since v${previous.versionNumber}` : "Critique scores"}
          </p>
          <button
            type="button"
            aria-expanded={showTimeline}
            onClick={() => setShowTimeline(s => !s)}
            className="text-xs text-amber-500 hover:text-amber-400"
          >
            {showTimeline ? "Hide timeline ▴" : "Show timeline ▾"}
          </button>
        </div>

        {current?.scores && current.scores.length > 0 ? (
          <div className="flex flex-wrap gap-2">
            {current.scores.map(score => {
              const before = previous?.scores?.find(s => s.criterion === score.criterion)?.mean
              const delta = before === undefined ? null : score.mean - before
              return (
                <span key={score.criterion} className="text-xs bg-zinc-900 border border-zinc-800 px-2 py-1 text-zinc-300">
                  {score.label} {before !== undefined && `${before.toFixed(1)} → `}
                  {score.mean.toFixed(1)}
                  {delta !== null && (
                    <span className={delta > 0.05 ? "text-amber-500" : "text-zinc-500"}>
                      {" "}({delta >= 0 ? "+" : ""}{delta.toFixed(1)})
                    </span>
                  )}
                </span>
              )
            })}
          </div>
        ) : (
          <p className="text-xs text-zinc-500">No Critique scores on this Version yet.</p>
        )}

        {showTimeline && (
          <ol aria-label="Timeline" className="relative border-l border-zinc-800 ml-2 mt-5 space-y-5">
            {thread.posts.map((p, index) => {
              const isCurrent = p.postId === currentPostId
              return (
                <li key={p.postId ?? `removed-${p.versionNumber}`} className="pl-5 relative">
                  <span
                    className={`absolute -left-[5px] top-1.5 h-2.5 w-2.5 rounded-full ${
                      p.removed ? "bg-zinc-800" : isCurrent ? "bg-amber-500" : "bg-zinc-500"
                    }`}
                  />
                  {p.removed || !p.postId ? (
                    <p className="text-xs italic text-zinc-600">v{p.versionNumber} — removed by owner</p>
                  ) : (
                    <Link href={`/post/${p.postId}`} className="block group">
                      <p className={`text-sm ${isCurrent ? "text-amber-500" : "text-zinc-200 group-hover:text-zinc-50"}`}>
                        v{p.versionNumber}
                        {p.postedAt && ` · ${formatDate(p.postedAt)}`} · {p.critiqueCount ?? 0}{" "}
                        {p.critiqueCount === 1 ? "Critique" : "Critiques"}
                      </p>
                      <p className="text-xs text-zinc-500 mt-0.5">
                        {p.versionNote ?? (index === 0 ? "Original Post" : "No Version Note")}
                      </p>
                      {p.scores && p.scores.length > 0 && (
                        <div className="mt-2 grid gap-1 sm:grid-cols-2 sm:gap-x-6">
                          {p.scores.map(s => (
                            <div key={s.criterion} className="flex items-center gap-2">
                              <span className="w-28 text-[10px] text-zinc-500 truncate">{s.label}</span>
                              <div className="flex-1 h-1 bg-zinc-800">
                                <div
                                  className={isCurrent ? "h-1 bg-amber-500" : "h-1 bg-zinc-500"}
                                  style={{ width: `${s.mean * 10}%` }}
                                />
                              </div>
                              <span className="text-[10px] text-zinc-400 w-6 text-right">{s.mean.toFixed(1)}</span>
                            </div>
                          ))}
                        </div>
                      )}
                    </Link>
                  )}
                </li>
              )
            })}
          </ol>
        )}
      </section>
    </div>
  )
}
