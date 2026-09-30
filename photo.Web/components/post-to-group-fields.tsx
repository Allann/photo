"use client"
import Link from "next/link"
import type { Group } from "@/lib/types"

export interface PostChoice {
  groupId: string
  ownerApproved: boolean
  critiqueRequested: boolean
}

export const noPost: PostChoice = { groupId: "", ownerApproved: false, critiqueRequested: false }

interface Props {
  groups: Group[]
  value: PostChoice
  onChange: (value: PostChoice) => void
  /** Offer "Don't post yet" as the first option. */
  optional?: boolean
}

/** Group picker plus the per-Post Owner Approval and Critique Request flags. */
export function PostToGroupFields({ groups, value, onChange, optional = false }: Props) {
  const postable = groups.filter(g => g.status === "Active")

  if (postable.length === 0) {
    return (
      <p className="text-xs text-zinc-500">
        Join a Group to Post your Works. <Link href="/" className="text-amber-500 hover:text-amber-400">Find a Group →</Link>
      </p>
    )
  }

  return (
    <div className="space-y-3">
      <div>
        <label htmlFor="post-group" className="block text-sm text-zinc-300 mb-2">
          Post to a Group{optional && " (optional)"}
        </label>
        <select
          id="post-group"
          value={value.groupId}
          onChange={e => onChange({ ...value, groupId: e.target.value })}
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 focus:outline-none focus:border-zinc-500"
        >
          {optional ? <option value="">Don&apos;t post yet</option> : <option value="" disabled>Choose a Group…</option>}
          {postable.map(g => (
            <option key={g.id} value={g.id}>
              {g.name}
            </option>
          ))}
        </select>
      </div>

      {value.groupId && (
        <div className="space-y-2">
          <label className="flex items-center gap-3 cursor-pointer">
            <input
              type="checkbox"
              checked={value.critiqueRequested}
              onChange={e => onChange({ ...value, critiqueRequested: e.target.checked })}
              className="accent-amber-500"
            />
            <span className="text-sm text-zinc-300">Request Critique</span>
          </label>
          <label className="flex items-center gap-3 cursor-pointer">
            <input
              type="checkbox"
              checked={value.ownerApproved}
              onChange={e => onChange({ ...value, ownerApproved: e.target.checked })}
              className="accent-amber-500"
            />
            <span className="text-sm text-zinc-300">Let guests see this Post (Owner Approval)</span>
          </label>
        </div>
      )}
    </div>
  )
}
