"use client"
// PROTOTYPE — four structurally different ways to show Follow-up links on a Post page.
// Question: how should a Post show the later Versions of its Work posted to the same Group
// (Follow-ups), and how does a Follow-up link back to where it started?
import Link from "next/link"
import { useState } from "react"
import { work, type StubPost, type StubScores } from "./data"

export interface VariantProps {
  post: StubPost
  thread: (StubPost & { removed: boolean })[]
  hrefs: Record<string, string>
}

// ---------- shared bits (the stub photo and small helpers only; each variant owns its layout) ----------

export function StubPhoto({ look, className = "" }: { look: StubPost["look"]; className?: string }) {
  return (
    <div className={`relative overflow-hidden bg-zinc-900 ${className}`} style={{ aspectRatio: "3/2" }}>
      <svg
        viewBox="0 0 300 200"
        className="absolute inset-0 w-full h-full"
        style={{
          filter: `brightness(${look.brightness})`,
          transform: `scale(${look.zoom})`,
          transformOrigin: "30% 45%",
        }}
      >
        <defs>
          <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="#1e3a5f" />
            <stop offset="60%" stopColor="#e07a3f" />
            <stop offset="100%" stopColor="#f4c26b" />
          </linearGradient>
        </defs>
        <rect width="300" height="200" fill="url(#sky)" />
        <circle cx="230" cy="150" r="28" fill="#ffd89a" opacity="0.8" />
        <path d="M0 132 C 60 120, 120 128, 300 110" stroke="#2b1d14" strokeWidth="6" fill="none" />
        <ellipse cx="95" cy="104" rx="26" ry="18" fill="#3b2a1e" />
        <circle cx="118" cy="86" r="13" fill="#4a3526" />
        <path d="M128 86 L150 90 L128 93 Z" fill="#2b1d14" />
        <path d="M70 108 L48 128 L76 116 Z" fill="#3b2a1e" />
      </svg>
      <span className="absolute bottom-2 right-2 text-[10px] text-white/70 bg-black/50 px-1.5 py-0.5">
        © {work.ownerAlias} · talovyn · stub image
      </span>
    </div>
  )
}

export const criteria: { key: keyof StubScores; label: string }[] = [
  { key: "exposure", label: "Exposure" },
  { key: "focus", label: "Focus & Sharpness" },
  { key: "composition", label: "Composition" },
  { key: "light", label: "Light" },
]

export function PostMeta({ post }: { post: StubPost }) {
  return (
    <div className="space-y-2 text-sm">
      <p className="text-xs text-zinc-500">{work.exif}</p>
      <p className="text-zinc-400">{work.shootingContext}</p>
      <p className="text-xs text-zinc-500">
        {post.appreciationCount} appreciations · {post.critiqueCount} critiques
      </p>
    </div>
  )
}

function earlierLive(thread: VariantProps["thread"], post: StubPost) {
  return thread.filter(p => p.versionNumber < post.versionNumber)
}
function later(thread: VariantProps["thread"], post: StubPost) {
  return thread.filter(p => p.versionNumber > post.versionNumber)
}

// ---------- A — Sub-heading (the idea from the grilling session) ----------

export function VariantA({ post, thread, hrefs }: VariantProps) {
  const before = earlierLive(thread, post)
  const after = later(thread, post)
  return (
    <div className="max-w-3xl mx-auto px-4 py-8">
      <StubPhoto look={post.look} />
      <div className="mt-4">
        <h1 className="text-lg font-medium text-zinc-100">{work.title}</h1>
        {/* The sub-heading: one line of links across the Work's Posts in this Group */}
        <p className="mt-1 text-sm text-zinc-400 flex flex-wrap gap-x-2">
          <span className="text-zinc-300">
            v{post.versionNumber} · {work.ownerAlias} · {post.postedAt}
          </span>
          {before.length > 0 && (
            <span>
              — follow-up to{" "}
              {before.map((p, i) => (
                <span key={p.id}>
                  {i > 0 && ", "}
                  {p.removed ? (
                    <span className="italic text-zinc-600">v{p.versionNumber} (removed by owner)</span>
                  ) : (
                    <Link href={hrefs[p.id]} className="text-amber-500 hover:text-amber-400">
                      v{p.versionNumber} · {p.postedAt}
                    </Link>
                  )}
                </span>
              ))}
            </span>
          )}
          {after.length > 0 && (
            <span>
              — followed up in{" "}
              {after.map((p, i) => (
                <span key={p.id}>
                  {i > 0 && ", "}
                  <Link href={hrefs[p.id]} className="text-amber-500 hover:text-amber-400">
                    v{p.versionNumber} · {p.postedAt}
                  </Link>
                </span>
              ))}
            </span>
          )}
        </p>
        {post.versionNote && (
          <p className="mt-3 text-sm text-zinc-300 border-l-2 border-amber-500 pl-3 italic">{post.versionNote}</p>
        )}
      </div>
      <div className="mt-6">
        <PostMeta post={post} />
      </div>
    </div>
  )
}

// ---------- B — Filmstrip with score deltas ----------

export function VariantB({ post, thread, hrefs }: VariantProps) {
  const previous = [...earlierLive(thread, post)].reverse().find(p => !p.removed)
  return (
    <div className="max-w-4xl mx-auto px-4 py-8">
      <div className="flex items-baseline justify-between mb-3">
        <h1 className="text-lg font-medium text-zinc-100">{work.title}</h1>
        <span className="text-xs text-zinc-500">
          {work.ownerAlias} · {work.groupName}
        </span>
      </div>
      <StubPhoto look={post.look} />

      <div className="mt-3 flex gap-2 overflow-x-auto pb-1">
        {thread.map(p =>
          p.removed ? (
            <div
              key={p.id}
              className="w-32 shrink-0 border border-dashed border-zinc-800 flex items-center justify-center text-[11px] text-zinc-600 text-center p-2"
              style={{ aspectRatio: "3/2" }}
            >
              v{p.versionNumber} removed by owner
            </div>
          ) : (
            <Link
              key={p.id}
              href={hrefs[p.id]}
              className={`w-32 shrink-0 block border ${p.id === post.id ? "border-amber-500" : "border-zinc-800 hover:border-zinc-600"}`}
            >
              <StubPhoto look={p.look} />
              <div className="px-1.5 py-1 text-[11px] text-zinc-400 flex justify-between">
                <span className={p.id === post.id ? "text-amber-500" : ""}>v{p.versionNumber}</span>
                <span>{p.postedAt}</span>
              </div>
            </Link>
          ),
        )}
      </div>

      {previous && post.scores && previous.scores && (
        <div className="mt-5">
          <p className="text-xs uppercase tracking-wider text-zinc-500 mb-2">
            Since v{previous.versionNumber}
          </p>
          <div className="flex flex-wrap gap-2">
            {criteria.map(c => {
              const delta = post.scores![c.key] - previous.scores![c.key]
              return (
                <span key={c.key} className="text-xs bg-zinc-900 border border-zinc-800 px-2 py-1 text-zinc-300">
                  {c.label} {previous.scores![c.key].toFixed(1)} → {post.scores![c.key].toFixed(1)}{" "}
                  <span className={delta > 0.05 ? "text-amber-500" : "text-zinc-500"}>
                    ({delta >= 0 ? "+" : ""}
                    {delta.toFixed(1)})
                  </span>
                </span>
              )
            })}
          </div>
        </div>
      )}
      {post.versionNote && <p className="mt-4 text-sm text-zinc-300 italic">“{post.versionNote}”</p>}
      <div className="mt-6">
        <PostMeta post={post} />
      </div>
    </div>
  )
}

// ---------- C — Timeline rail beside the photo ----------

export function VariantC({ post, thread, hrefs }: VariantProps) {
  return (
    <div className="max-w-6xl mx-auto px-4 py-8 grid gap-8 lg:grid-cols-[1fr_300px]">
      <div>
        <StubPhoto look={post.look} />
        <h1 className="mt-4 text-lg font-medium text-zinc-100">{work.title}</h1>
        <p className="text-sm text-zinc-500 mb-4">
          {work.ownerAlias} · {work.groupName} · {post.postedAt}
        </p>
        <PostMeta post={post} />
      </div>

      <aside>
        <p className="text-xs uppercase tracking-wider text-zinc-500 mb-4">This Work in {work.groupName}</p>
        <ol className="relative border-l border-zinc-800 ml-2 space-y-6">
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
                      v{p.versionNumber} · {p.postedAt}
                      {current && <span className="text-xs text-zinc-500"> (viewing)</span>}
                    </p>
                    <p className="text-xs text-zinc-500 mt-0.5">
                      {p.versionNote ?? "Original post"}
                    </p>
                    {p.scores && (
                      <div className="mt-2 space-y-1">
                        {criteria.map(c => (
                          <div key={c.key} className="flex items-center gap-2">
                            <span className="w-24 text-[10px] text-zinc-500 truncate">{c.label}</span>
                            <div className="flex-1 h-1 bg-zinc-800">
                              <div
                                className={current ? "h-1 bg-amber-500" : "h-1 bg-zinc-500"}
                                style={{ width: `${p.scores![c.key] * 10}%` }}
                              />
                            </div>
                            <span className="text-[10px] text-zinc-400 w-6 text-right">
                              {p.scores![c.key].toFixed(1)}
                            </span>
                          </div>
                        ))}
                      </div>
                    )}
                    <p className="text-[11px] text-zinc-600 mt-1">{p.critiqueCount} critiques</p>
                  </Link>
                )}
              </li>
            )
          })}
        </ol>
      </aside>
    </div>
  )
}

// ---------- D — Before/after compare banner ----------

export function VariantD({ post, thread, hrefs }: VariantProps) {
  const live = thread.filter(p => !p.removed)
  const previous = [...live].reverse().find(p => p.versionNumber < post.versionNumber)
  const latest = live[live.length - 1]
  // A Follow-up compares against the Version before it; the original compares against the latest Follow-up.
  const other = previous ?? (latest.id !== post.id ? latest : undefined)
  const [split, setSplit] = useState(50)
  const [left, right] = other && other.versionNumber < post.versionNumber ? [other, post] : [post, other]

  return (
    <div className="max-w-3xl mx-auto px-4 py-8">
      {other && (
        <div className="mb-4 border border-amber-500/40 bg-amber-500/5 px-4 py-3 text-sm flex flex-wrap items-center justify-between gap-2">
          <span className="text-zinc-300">
            {previous ? (
              <>This is a Follow-up — v{post.versionNumber} of a Work first posted here on {thread[0].postedAt}.</>
            ) : (
              <>
                {work.ownerAlias} followed this up {live.length - 1} time{live.length > 2 ? "s" : ""}. Latest: v
                {latest.versionNumber}, {latest.postedAt}.
              </>
            )}
          </span>
          <Link href={hrefs[other.id]} className="text-amber-500 hover:text-amber-400 whitespace-nowrap">
            Open v{other.versionNumber} →
          </Link>
        </div>
      )}

      {other && right ? (
        <div>
          <div className="relative select-none">
            <StubPhoto look={right.look} />
            <div className="absolute inset-0" style={{ clipPath: `inset(0 ${100 - split}% 0 0)` }}>
              <StubPhoto look={left.look} />
            </div>
            <div className="absolute top-0 bottom-0 w-px bg-amber-500" style={{ left: `${split}%` }} />
            <span className="absolute top-2 left-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{left.versionNumber}</span>
            <span className="absolute top-2 right-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{right.versionNumber}</span>
          </div>
          <input
            type="range"
            min={0}
            max={100}
            value={split}
            onChange={e => setSplit(Number(e.target.value))}
            className="w-full mt-2 accent-amber-500"
            aria-label="Compare Versions"
          />
        </div>
      ) : (
        <StubPhoto look={post.look} />
      )}

      <h1 className="mt-4 text-lg font-medium text-zinc-100">{work.title}</h1>
      <p className="text-sm text-zinc-500 mb-3">
        v{post.versionNumber} · {work.ownerAlias} · {work.groupName} · {post.postedAt}
      </p>
      {post.versionNote && <p className="mb-4 text-sm text-zinc-300">What changed: {post.versionNote}</p>}
      <PostMeta post={post} />
    </div>
  )
}
