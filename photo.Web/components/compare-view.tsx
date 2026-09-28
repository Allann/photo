"use client"
import Image from "next/image"
import { useState } from "react"
import { getImageSrc } from "@/lib/image"
import type { FollowUpEntry } from "@/lib/types"

interface Props {
  current: FollowUpEntry
  previous: FollowUpEntry
  initial: FollowUpEntry
  sameVersion: boolean
}

function Photo({ entry }: { entry: FollowUpEntry }) {
  return (
    <Image
      src={getImageSrc(entry.masterId ?? entry.thumbnailId!)}
      alt={`Version ${entry.versionNumber}`}
      fill
      className="object-contain"
      unoptimized
    />
  )
}

/** Before/after slider on the latest Post, against the previous Version (default) or the initial one. */
export function CompareView({ current, previous, initial, sameVersion }: Props) {
  const [against, setAgainst] = useState<"previous" | "initial">("previous")
  const [split, setSplit] = useState(50)
  const before = against === "initial" ? initial : previous

  return (
    <div>
      <div className="relative w-full bg-zinc-900 select-none" style={{ aspectRatio: "3/2" }}>
        <Photo entry={current} />
        <div className="absolute inset-0" style={{ clipPath: `inset(0 ${100 - split}% 0 0)` }}>
          <Photo entry={before} />
        </div>
        <div className="absolute top-0 bottom-0 w-px bg-amber-500" style={{ left: `${split}%` }} />
        <span className="absolute top-2 left-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{before.versionNumber}</span>
        <span className="absolute top-2 right-2 text-xs bg-black/60 text-zinc-100 px-1.5">v{current.versionNumber}</span>
      </div>
      <div className="mt-2 flex flex-wrap items-center gap-3">
        <input
          type="range"
          min={0}
          max={100}
          value={split}
          onChange={e => setSplit(Number(e.target.value))}
          className="flex-1 min-w-40 accent-amber-500"
          aria-label="Compare Versions"
        />
        <div className="flex text-xs border border-zinc-800" role="group" aria-label="Compare against">
          <button
            type="button"
            aria-pressed={against === "previous"}
            onClick={() => setAgainst("previous")}
            className={`px-2 py-1 ${against === "previous" ? "bg-zinc-800 text-zinc-100" : "text-zinc-500"}`}
          >
            Previous (v{previous.versionNumber})
          </button>
          <button
            type="button"
            aria-pressed={against === "initial"}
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
