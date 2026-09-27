"use client"
// PROTOTYPE — variant E: the combination chosen after reviewing A–D.
//   Guest / Free Tier viewer → A: final Version only; links to other Versions open a "Paid Tier" prompt.
//   Free Tier critic → as Free, but earlier Posts they wrote a Critique on stay viewable.
//   Paid Tier viewer / owner → B: filmstrip + score changes by default; "Show timeline" expands C's rail.
//   Viewing the final Version (Paid / owner) → D: before/after compare, against previous (default) or initial.
import Link from "next/link"
import { useState } from "react"
import { work, type StubPost } from "./data"
import { criteria, PostMeta, StubPhoto, type VariantProps } from "./variants"

export type Viewer = "guest" | "free" | "critic" | "paid" | "owner"

// Stub: the "critic" viewer wrote a Critique on v1.
const critiquedBy: Record<Viewer, string[]> = { guest: [], free: [], critic: ["p1"], paid: [], owner: [] }

export function VariantCombined({ post, thread, hrefs, viewer }: VariantProps & { viewer: Viewer }) {
  const live = thread.filter(p => !p.removed)
  const final = live[live.length - 1]
  const canSeeProgression = viewer === "paid" || viewer === "owner"

  return canSeeProgression ? (
    <ProgressionView post={post} thread={thread} hrefs={hrefs} final={final} live={live} />
  ) : (
    <FinalOnlyView post={post} thread={thread} hrefs={hrefs} final={final} viewer={viewer} />
  )
}

// ---------- Guest / Free: A, final Version only ----------

function FinalOnlyView({ post, thread, hrefs, final, viewer }: VariantProps & { final: StubPost; viewer: Viewer }) {
  const [gatedVersion, setGatedVersion] = useState<number | null>(null)
  const critiqued = critiquedBy[viewer]
  // Free viewers see the latest Post, unless they are opening an earlier Post they critiqued.
  const shown = critiqued.includes(post.id) ? post : final
  const others = thread.filter(p => p.id !== shown.id)

  return (
    <div className="max-w-3xl mx-auto px-4 py-8">
      <StubPhoto look={shown.look} />
      {shown.id !== final.id && (
        <div className="mt-3 border border-amber-500/40 bg-amber-500/5 px-4 py-2 text-sm text-zinc-300 flex justify-between gap-2">
          <span>You critiqued this version.</span>
          <Link href={hrefs[final.id]} className="text-amber-500 hover:text-amber-400 whitespace-nowrap">
            See how it turned out: v{final.versionNumber} →
          </Link>
        </div>
      )}
      <div className="mt-4">
        <h1 className="text-lg font-medium text-zinc-100">{work.title}</h1>
        <p className="mt-1 text-sm text-zinc-400 flex flex-wrap gap-x-2">
          <span className="text-zinc-300">
            v{shown.versionNumber} · {work.ownerAlias} · {shown.postedAt}
          </span>
          {others.length > 0 && (
            <span>
              — other versions:{" "}
              {others.map((p, i) => (
                <span key={p.id}>
                  {i > 0 && ", "}
                  {p.removed ? (
                    <span className="italic text-zinc-600">v{p.versionNumber} (removed by owner)</span>
                  ) : critiqued.includes(p.id) || p.id === final.id ? (
                    <Link href={hrefs[p.id]} className="text-amber-500 hover:text-amber-400">
                      v{p.versionNumber} · {p.postedAt}
                      {critiqued.includes(p.id) && " (you critiqued)"}
                    </Link>
                  ) : (
                    <button
                      type="button"
                      onClick={() => setGatedVersion(p.versionNumber)}
                      className="text-amber-500 hover:text-amber-400"
                    >
                      v{p.versionNumber} · {p.postedAt} 🔒
                    </button>
                  )}
                </span>
              ))}
            </span>
          )}
        </p>
      </div>
      <div className="mt-6">
        <PostMeta post={shown} />
      </div>

      {gatedVersion !== null && (
        <div className="fixed inset-0 z-50 bg-black/80 flex items-center justify-center p-4" onClick={() => setGatedVersion(null)}>
          <div className="bg-zinc-900 border border-zinc-800 max-w-sm w-full p-6" onClick={e => e.stopPropagation()}>
            <p className="text-xs uppercase tracking-wider text-amber-500 mb-2">Paid Tier</p>
            <h2 className="text-base font-medium text-zinc-100">See how this Work progressed</h2>
            <p className="mt-2 text-sm text-zinc-400">
              v{gatedVersion} is one of {thread.length} Versions {work.ownerAlias} posted here. Paid Tier Members can step
              through every Version, compare before and after, and see how the Critique scores changed.
            </p>
            <div className="mt-5 flex gap-3">
              <button type="button" className="bg-amber-500 text-zinc-950 text-sm font-medium px-4 py-2">
                {viewer === "guest" ? "Join and upgrade" : "Upgrade to Paid Tier"}
              </button>
              <button type="button" onClick={() => setGatedVersion(null)} className="text-sm text-zinc-400 px-2">
                Not now
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

// ---------- Paid / owner: B by default, C on expand, D on the final Version ----------

function ProgressionView({
  post,
  thread,
  hrefs,
  final,
  live,
}: VariantProps & { final: StubPost; live: StubPost[] }) {
  const [showTimeline, setShowTimeline] = useState(false)
  const previous = [...live].reverse().find(p => p.versionNumber < post.versionNumber)
  const isFinal = post.id === final.id && live.length > 1

  return (
    <div className="max-w-4xl mx-auto px-4 py-8">
      <div className="flex items-baseline justify-between mb-3">
        <h1 className="text-lg font-medium text-zinc-100">{work.title}</h1>
        <span className="text-xs text-zinc-500">
          v{post.versionNumber} · {work.ownerAlias} · {work.groupName} · {post.postedAt}
        </span>
      </div>

      {isFinal ? <CompareView post={post} live={live} /> : <StubPhoto look={post.look} />}

      {/* B — filmstrip */}
      <div className="mt-3 flex gap-2 overflow-x-auto pb-1">
        {thread.map(p =>
          p.removed ? (
            <div
              key={p.id}
              className="w-28 shrink-0 border border-dashed border-zinc-800 flex items-center justify-center text-[11px] text-zinc-600 text-center p-2"
              style={{ aspectRatio: "3/2" }}
            >
              v{p.versionNumber} removed by owner
            </div>
          ) : (
            <Link
              key={p.id}
              href={hrefs[p.id]}
              className={`w-28 shrink-0 block border ${p.id === post.id ? "border-amber-500" : "border-zinc-800 hover:border-zinc-600"}`}
            >
              <StubPhoto look={p.look} />
              <div className="px-1.5 py-1 text-[11px] text-zinc-400 flex justify-between">
                <span className={p.id === post.id ? "text-amber-500" : ""}>
                  v{p.versionNumber}
                  {p.id === final.id && " · latest"}
                </span>
                <span>{p.postedAt}</span>
              </div>
            </Link>
          ),
        )}
      </div>

      {/* B — simple score detail, with C as the expanded view */}
      <div className="mt-5 border border-zinc-800 bg-zinc-900/50 p-4">
        <div className="flex items-center justify-between mb-2">
          <p className="text-xs uppercase tracking-wider text-zinc-500">
            {previous ? `Since v${previous.versionNumber}` : "Critique scores"}
          </p>
          <button
            type="button"
            onClick={() => setShowTimeline(s => !s)}
            className="text-xs text-amber-500 hover:text-amber-400"
          >
            {showTimeline ? "Hide timeline ▴" : "Show timeline ▾"}
          </button>
        </div>

        {post.scores && (
          <div className="flex flex-wrap gap-2">
            {criteria.map(c => {
              const now = post.scores![c.key]
              const before = previous?.scores?.[c.key]
              const delta = before === undefined ? null : now - before
              return (
                <span key={c.key} className="text-xs bg-zinc-900 border border-zinc-800 px-2 py-1 text-zinc-300">
                  {c.label} {before !== undefined && `${before.toFixed(1)} → `}
                  {now.toFixed(1)}
                  {delta !== null && (
                    <span className={delta > 0.05 ? "text-amber-500" : "text-zinc-500"}>
                      {" "}
                      ({delta >= 0 ? "+" : ""}
                      {delta.toFixed(1)})
                    </span>
                  )}
                </span>
              )
            })}
          </div>
        )}

        {/* C — timeline rail, expanded */}
        {showTimeline && (
          <ol className="relative border-l border-zinc-800 ml-2 mt-5 space-y-5">
            {thread.map(p => {
              const current = p.id === post.id
              return (
                <li key={p.id} className="pl-5 relative">
                  <span
                    className={`absolute -left-[5px] top-1.5 h-2.5 w-2.5 rounded-full ${
                      p.removed ? "bg-zinc-800" : current ? "bg-amber-500" : "bg-zinc-500"
                    }`}
                  />
                  {p.removed ? (
                    <p className="text-xs italic text-zinc-600">v{p.versionNumber} — removed by owner</p>
                  ) : (
                    <Link href={hrefs[p.id]} className="block group">
                      <p className={`text-sm ${current ? "text-amber-500" : "text-zinc-200 group-hover:text-zinc-50"}`}>
                        v{p.versionNumber} · {p.postedAt} · {p.critiqueCount} critiques
                      </p>
                      <p className="text-xs text-zinc-500 mt-0.5">{p.versionNote ?? "Original post"}</p>
                      {p.scores && (
                        <div className="mt-2 grid gap-1 sm:grid-cols-2 sm:gap-x-6">
                          {criteria.map(c => (
                            <div key={c.key} className="flex items-center gap-2">
                              <span className="w-24 text-[10px] text-zinc-500 truncate">{c.label}</span>
                              <div className="flex-1 h-1 bg-zinc-800">
                                <div
                                  className={current ? "h-1 bg-amber-500" : "h-1 bg-zinc-500"}
                                  style={{ width: `${p.scores![c.key] * 10}%` }}
                                />
                              </div>
                              <span className="text-[10px] text-zinc-400 w-6 text-right">{p.scores![c.key].toFixed(1)}</span>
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
      </div>

      {post.versionNote && <p className="mt-4 text-sm text-zinc-300 italic">“{post.versionNote}”</p>}
      <div className="mt-6">
        <PostMeta post={post} />
      </div>
    </div>
  )
}

// ---------- D — before/after on the final Version, previous (default) or initial ----------

function CompareView({ post, live }: { post: StubPost; live: StubPost[] }) {
  const earlier = live.filter(p => p.versionNumber < post.versionNumber)
  const previous = earlier[earlier.length - 1]
  const initial = earlier[0]
  const [against, setAgainst] = useState<"previous" | "initial">("previous")
  const [split, setSplit] = useState(50)
  const before = against === "initial" ? initial : previous
  const sameVersion = previous.id === initial.id

  return (
    <div>
      <div className="relative select-none">
        <StubPhoto look={post.look} />
        <div className="absolute inset-0" style={{ clipPath: `inset(0 ${100 - split}% 0 0)` }}>
          <StubPhoto look={before.look} />
        </div>
        <div className="absolute top-0 bottom-0 w-px bg-amber-500" style={{ left: `${split}%` }} />
        <span className="absolute top-2 left-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{before.versionNumber}</span>
        <span className="absolute top-2 right-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{post.versionNumber}</span>
      </div>
      <div className="mt-2 flex items-center gap-3">
        <input
          type="range"
          min={0}
          max={100}
          value={split}
          onChange={e => setSplit(Number(e.target.value))}
          className="flex-1 accent-amber-500"
          aria-label="Compare Versions"
        />
        <div className="flex text-xs border border-zinc-800" role="group" aria-label="Compare against">
          <button
            type="button"
            onClick={() => setAgainst("previous")}
            className={`px-2 py-1 ${against === "previous" ? "bg-zinc-800 text-zinc-100" : "text-zinc-500"}`}
          >
            Previous (v{previous.versionNumber})
          </button>
          <button
            type="button"
            disabled={sameVersion}
            onClick={() => setAgainst("initial")}
            className={`px-2 py-1 ${against === "initial" ? "bg-zinc-800 text-zinc-100" : "text-zinc-500"} disabled:opacity-40`}
          >
            Initial (v{initial.versionNumber})
          </button>
        </div>
      </div>
    </div>
  )
}
