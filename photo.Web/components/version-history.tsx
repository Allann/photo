import Image from "next/image"
import { ExifDisplay } from "@/components/exif-display"
import { getImageSrc } from "@/lib/image"
import type { Version } from "@/lib/types"

/** A Work's Versions in order, oldest first, so the owner can see the progression. */
export function VersionHistory({
  versions,
  currentNumber,
  actions,
}: {
  versions: Version[]
  currentNumber: number
  /** Per-Version controls, such as deleting it. */
  actions?: (version: Version) => React.ReactNode
}) {
  return (
    <ol className="space-y-4" aria-label="Versions">
      {versions.map(version => (
        <li key={version.id} className="flex flex-col sm:flex-row gap-4 bg-zinc-900 border border-zinc-800 p-3">
          <div className="relative w-full sm:w-48 shrink-0" style={{ aspectRatio: "4/3" }}>
            <Image
              src={getImageSrc(version.thumbnailId)}
              alt={`Version ${version.number}`}
              fill
              className="object-cover"
              sizes="(max-width: 640px) 100vw, 12rem"
              unoptimized
            />
          </div>
          <div className="space-y-2 min-w-0">
            <p className="text-sm text-zinc-100">
              Version {version.number}
              {version.number === currentNumber && (
                <span className="ml-2 text-xs px-2 py-0.5 rounded-full bg-amber-500/15 text-amber-400">Current</span>
              )}
            </p>
            <p className="text-xs text-zinc-500">
              Added {new Date(version.createdAt).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })}
            </p>
            {version.note ? (
              <p className="text-sm text-zinc-300 whitespace-pre-line">{version.note}</p>
            ) : (
              <p className="text-sm text-zinc-600">No Version Note</p>
            )}
            <ExifDisplay exif={version.exif} />
            {actions?.(version)}
          </div>
        </li>
      ))}
    </ol>
  )
}
