"use client"
import Link from "next/link"
import { useMembership } from "@/lib/api/groups"
import type { Group } from "@/lib/types"

interface Props {
  group: Group
  /** Signed in: the card offers Join, or shows Joined. */
  accessToken?: string
}

function statusBadge(status: Group["status"]) {
  const base = "text-xs px-2 py-0.5 rounded-full shrink-0"
  switch (status) {
    case "Active":
      return `${base} bg-zinc-800 text-zinc-300`
    case "Dormant":
      return `${base} border border-zinc-700 text-zinc-500`
    case "Archived":
      return `${base} text-zinc-600`
  }
}

export function GroupCard({ group, accessToken }: Props) {
  return (
    <div className="relative">
      <Link
        href={`/groups/${group.id}`}
        className="block p-4 bg-zinc-900 border border-zinc-800 hover:border-zinc-600 transition-colors"
      >
        <div className="flex items-start justify-between gap-2">
          <div>
            <h3 className="text-sm font-medium text-zinc-100">{group.name}</h3>
            <p className="text-xs text-zinc-500 mt-0.5">{group.taxonomyPath}</p>
          </div>
          <span className={statusBadge(group.status)}>
            {group.status}
          </span>
        </div>
        <p className="text-xs text-zinc-500 mt-2">{group.memberCount} members</p>
      </Link>
      {accessToken && group.status !== "Archived" && (
        <div className="absolute right-4 bottom-4">
          {group.isMember ? (
            <span className="text-xs text-zinc-500">Joined</span>
          ) : (
            <JoinButton groupId={group.id} groupName={group.name} accessToken={accessToken} />
          )}
        </div>
      )}
    </div>
  )
}

function JoinButton({ groupId, groupName, accessToken }: { groupId: string; groupName: string; accessToken: string }) {
  const { join } = useMembership(groupId, accessToken)
  return (
    <div className="text-right">
      <button
        type="button"
        onClick={() => join.mutate()}
        disabled={join.isPending}
        aria-label={`Join ${groupName}`}
        className="text-xs bg-amber-500 hover:bg-amber-600 disabled:bg-zinc-700 text-zinc-950 font-medium px-2 py-1"
      >
        {join.isPending ? "Joining…" : "Join"}
      </button>
      {join.isError && <p role="alert" className="mt-1 text-xs text-red-400">Could not join.</p>}
    </div>
  )
}
