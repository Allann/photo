"use client"
import { useState, useRef, type ChangeEvent, type FormEvent } from "react"
import { Button } from "@/components/ui/button"
import { PostToGroupFields, noPost, type PostChoice } from "@/components/post-to-group-fields"
import type { Group } from "@/lib/types"

const MAX_BYTES = 25 * 1024 * 1024

export type SubmitResult = { ok: true } | { ok: false; error: string }

interface Props {
  /** Groups the Member belongs to; when given, the form also offers to Post the new Work. */
  groups?: Group[]
  defaultGroupId?: string
  onSubmit: (form: FormData, post: PostChoice) => Promise<SubmitResult>
}

/** Shares a JPG as a new Work, and optionally Posts it to a Group straight away. */
export function UploadForm({ groups = [], defaultGroupId, onSubmit }: Props) {
  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [context, setContext] = useState("")
  const [post, setPost] = useState<PostChoice>({ ...noPost, groupId: defaultGroupId ?? "" })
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
    form.append("shootingContext", context)

    setSubmitting(true)
    setSubmitError(null)
    try {
      const result = await onSubmit(form, post)
      if (!result.ok) setSubmitError(result.error)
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

      <div>
        <label htmlFor="shooting-context" className="block text-sm text-zinc-300 mb-2">
          Shooting context (optional)
        </label>
        <textarea
          id="shooting-context"
          value={context}
          onChange={e => setContext(e.target.value)}
          rows={3}
          maxLength={2000}
          placeholder="Conditions, intent, equipment notes…"
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
        />
      </div>

      {groups.length > 0 && (
        <PostToGroupFields groups={groups} value={post} onChange={setPost} optional />
      )}

      {submitError && (
        <p role="alert" className="text-sm text-red-400">{submitError}</p>
      )}

      <Button
        type="submit"
        disabled={!file || submitting}
        className="bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium"
      >
        {submitting ? "Sharing…" : "Share"}
      </Button>
    </form>
  )
}
