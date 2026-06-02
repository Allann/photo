"use client"
import { useState, useRef, type ChangeEvent, type FormEvent } from "react"
import { Button } from "@/components/ui/button"
import type { Group } from "@/lib/types"

const MAX_BYTES = 25 * 1024 * 1024

interface Props {
  groups: Group[]
  defaultGroupSlug?: string
  onSubmit: (form: FormData) => Promise<void>
}

export function UploadForm({ groups, defaultGroupSlug, onSubmit }: Props) {
  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [context, setContext] = useState("")
  const [critiqueRequested, setCritiqueRequested] = useState(false)
  const [ownerApproved, setOwnerApproved] = useState(false)
  const [selectedGroup, setSelectedGroup] = useState(defaultGroupSlug ?? groups[0]?.slug ?? "")
  const [submitting, setSubmitting] = useState(false)
  const inputRef = useRef<HTMLInputElement>(null)

  function handleFileChange(e: ChangeEvent<HTMLInputElement>) {
    const selected = e.target.files?.[0] ?? null
    setFileError(null)
    setFile(null)

    if (!selected) return

    if (selected.type !== "image/jpeg") {
      setFileError("Only JPEG files are accepted.")
      return
    }
    if (selected.size > MAX_BYTES) {
      setFileError("File must be under 25 MB.")
      return
    }
    setFile(selected)
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    if (!file) return

    const form = new FormData()
    form.append("photo", file)
    form.append("groupSlug", selectedGroup)
    form.append("shootingContext", context)
    form.append("critiqueRequested", String(critiqueRequested))
    form.append("ownerApproved", String(ownerApproved))

    setSubmitting(true)
    try {
      await onSubmit(form)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-6 max-w-lg">
      <div>
        <label htmlFor="photo-input" className="block text-sm text-zinc-300 mb-2">
          Photo
        </label>
        <div
          className="border-2 border-dashed border-zinc-700 hover:border-zinc-500 transition-colors p-8 text-center cursor-pointer"
          onClick={() => inputRef.current?.click()}
        >
          {file ? (
            <p className="text-sm text-zinc-300">{file.name}</p>
          ) : (
            <p className="text-sm text-zinc-500">
              Drag and drop or <span className="text-amber-500">browse</span>
            </p>
          )}
          <input
            ref={inputRef}
            id="photo-input"
            type="file"
            accept="image/jpeg"
            className="sr-only"
            onChange={handleFileChange}
          />
        </div>
        {fileError && (
          <p className="mt-2 text-xs text-red-400">{fileError}</p>
        )}
      </div>

      {groups.length > 0 && (
        <div>
          <label className="block text-sm text-zinc-300 mb-2">Group</label>
          <select
            value={selectedGroup}
            onChange={e => setSelectedGroup(e.target.value)}
            className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 focus:outline-none focus:border-zinc-500"
          >
            {groups.map(g => (
              <option key={g.id} value={g.slug}>
                {g.name}
              </option>
            ))}
          </select>
        </div>
      )}

      <div>
        <label className="block text-sm text-zinc-300 mb-2">Shooting context (optional)</label>
        <textarea
          value={context}
          onChange={e => setContext(e.target.value)}
          rows={3}
          placeholder="Conditions, intent, equipment notes…"
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
        />
      </div>

      <div className="space-y-3">
        <label className="flex items-center gap-3 cursor-pointer">
          <input
            type="checkbox"
            checked={critiqueRequested}
            onChange={e => setCritiqueRequested(e.target.checked)}
            className="accent-amber-500"
          />
          <span className="text-sm text-zinc-300">Open to Critique</span>
        </label>
        <label className="flex items-center gap-3 cursor-pointer">
          <input
            type="checkbox"
            checked={ownerApproved}
            onChange={e => setOwnerApproved(e.target.checked)}
            className="accent-amber-500"
          />
          <span className="text-sm text-zinc-300">Approve for public visibility</span>
        </label>
      </div>

      <Button
        type="submit"
        disabled={!file || submitting}
        className="bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium"
      >
        {submitting ? "Uploading…" : "Upload"}
      </Button>
    </form>
  )
}
