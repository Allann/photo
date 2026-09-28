"use client"
import Image from "next/image"
import Link from "next/link"
import { useState } from "react"
import { ExifDisplay } from "@/components/exif-display"
import { updateShootingContext } from "@/lib/actions/works"
import { getImageSrc } from "@/lib/image"
import type { Work } from "@/lib/types"

interface Props {
  work: Work
  children?: React.ReactNode
}

export function WorkCard({ work, children }: Props) {
  const [editing, setEditing] = useState(false)
  const [draft, setDraft] = useState(work.shootingContext ?? "")
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function save() {
    setSaving(true)
    setError(null)
    const result = await updateShootingContext(work.id, draft)
    setSaving(false)
    if (result.ok) setEditing(false)
    else setError(result.error)
  }

  const version = work.currentVersion

  return (
    <div className="bg-zinc-900 border border-zinc-800">
      <div className="relative w-full" style={{ aspectRatio: "4/3" }}>
        <Image
          src={getImageSrc(version.thumbnailId)}
          alt="Work"
          fill
          className="object-cover"
          sizes="(max-width: 768px) 100vw, 33vw"
          unoptimized
        />
      </div>
      <div className="p-3 space-y-3">
        <div className="flex items-center gap-2 text-xs text-zinc-500">
          <span>Version {version.number}</span>
          <span>·</span>
          <span>{work.exhibited ? "Exhibited" : "Not Exhibited"}</span>
          <span>·</span>
          <span>{work.postCount === 0 ? "Not Posted" : `${work.postCount} ${work.postCount === 1 ? "Post" : "Posts"}`}</span>
        </div>

        <ExifDisplay exif={version.exif} />

        {version.note && <p className="text-xs text-zinc-500">{version.note}</p>}

        <Link href={`/studio/works/${work.id}`} className="block text-xs text-amber-500 hover:text-amber-400">
          {work.versions.length === 1 ? "Add a Version…" : `All ${work.versions.length} Versions · add another…`}
        </Link>

        {editing ? (
          <div className="space-y-2">
            <textarea
              aria-label="Shooting context"
              value={draft}
              onChange={e => setDraft(e.target.value)}
              rows={3}
              maxLength={2000}
              className="w-full bg-zinc-950 border border-zinc-700 text-zinc-100 text-sm px-2 py-1.5 focus:outline-none focus:border-zinc-500 resize-none"
            />
            {error && <p className="text-xs text-red-400">{error}</p>}
            <div className="flex gap-3 text-xs">
              <button onClick={save} disabled={saving} className="text-amber-500 hover:text-amber-400">
                {saving ? "Saving…" : "Save"}
              </button>
              <button onClick={() => { setEditing(false); setDraft(work.shootingContext ?? "") }} className="text-zinc-500 hover:text-zinc-300">
                Cancel
              </button>
            </div>
          </div>
        ) : (
          <button onClick={() => setEditing(true)} className="block text-left text-sm w-full group">
            {work.shootingContext ? (
              <span className="text-zinc-400">{work.shootingContext}</span>
            ) : (
              <span className="text-zinc-600">Add shooting context…</span>
            )}
            <span className="ml-2 text-xs text-zinc-600 group-hover:text-zinc-400">Edit</span>
          </button>
        )}

        {children}
      </div>
    </div>
  )
}
