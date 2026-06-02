import Link from "next/link"
import type { Group } from "@/lib/types"

interface Props {
  group: Group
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

export function GroupCard({ group }: Props) {
  return (
    <Link
      href={`/groups/${group.slug}`}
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
  )
}
