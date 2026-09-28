"use client"
import { useState, type ChangeEvent, type FormEvent } from "react"
import { Button } from "@/components/ui/button"
import type { SubmitResult } from "@/components/upload-form"
import { photoFileError } from "@/lib/photo-file"

interface Props {
  nextNumber: number
  onSubmit: (form: FormData) => Promise<SubmitResult>
}

/** Uploads a JPG as the next Version of a Work the owner chose, with an optional Version Note. */
export function AddVersionForm({ nextNumber, onSubmit }: Props) {
  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [note, setNote] = useState("")
  const [submitting, setSubmitting] = useState(false)

  function handleFileChange(e: ChangeEvent<HTMLInputElement>) {
    const selected = e.target.files?.[0] ?? null
    setFile(null)
    setFileError(null)
    if (!selected) return

    const error = photoFileError(selected)
    if (error) setFileError(error)
    else setFile(selected)
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    if (!file) return
    const formElement = e.currentTarget

    const form = new FormData()
    form.append("photo", file)
    form.append("versionNote", note)

    setSubmitting(true)
    setSubmitError(null)
    try {
      const result = await onSubmit(form)
      if (result.ok) {
        formElement.reset()
        setFile(null)
        setNote("")
      } else {
        setSubmitError(result.error)
      }
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-4 max-w-lg">
      <div>
        <label htmlFor="version-photo" className="block text-sm text-zinc-300 mb-2">
          Photo for Version {nextNumber}
        </label>
        <input
          id="version-photo"
          type="file"
          accept="image/jpeg"
          onChange={handleFileChange}
          className="block w-full text-sm text-zinc-400 file:mr-3 file:border-0 file:bg-zinc-800 file:px-3 file:py-1.5 file:text-zinc-200 hover:file:bg-zinc-700"
        />
        {fileError && <p className="mt-2 text-xs text-red-400">{fileError}</p>}
      </div>

      <div>
        <label htmlFor="version-note" className="block text-sm text-zinc-300 mb-2">
          Version Note (optional)
        </label>
        <textarea
          id="version-note"
          value={note}
          onChange={e => setNote(e.target.value)}
          rows={2}
          maxLength={500}
          placeholder="What changed? e.g. pulled highlights back after feedback"
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
        />
      </div>

      {submitError && <p role="alert" className="text-sm text-red-400">{submitError}</p>}

      <Button
        type="submit"
        disabled={!file || submitting}
        className="bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium"
      >
        {submitting ? "Uploading…" : `Add Version ${nextNumber}`}
      </Button>
    </form>
  )
}
