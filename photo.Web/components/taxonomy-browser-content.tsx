"use client"
import Link from "next/link"
import { useState } from "react"
import { useSession } from "next-auth/react"
import { useTaxonomyTree, useGroups } from "@/lib/api/taxonomy"
import { TaxonomyTree } from "@/components/taxonomy-tree"
import { GroupCard } from "@/components/group-card"
import { Skeleton } from "@/components/ui/skeleton"
import type { TaxonomyNode } from "@/lib/types"

export function TaxonomyBrowserContent() {
  const [activeNode, setActiveNode] = useState<TaxonomyNode | null>(null)
  const { data: tree = [], isLoading } = useTaxonomyTree()
  const { data: session } = useSession()
  const accessToken = session?.error ? undefined : session?.accessToken
  const { data: groups = [], isLoading: groupsLoading } = useGroups(activeNode?.id ?? "", accessToken)

  return (
    <div className="max-w-6xl mx-auto px-4 py-8">
      <div className="flex flex-col md:flex-row gap-8">
        <aside className="w-full md:w-56 shrink-0">
          <p className="text-xs text-zinc-500 uppercase tracking-wider mb-3">Browse</p>
          {isLoading ? (
            <div className="space-y-2">
              {Array.from({ length: 5 }).map((_, i) => (
                <Skeleton key={i} className="h-5 w-full bg-zinc-800" />
              ))}
            </div>
          ) : (
            <TaxonomyTree
              nodes={tree}
              activeSlug={activeNode?.slug}
              onNodeSelect={setActiveNode}
            />
          )}
        </aside>

        <main className="flex-1">
          {accessToken && (
            <Link
              href={activeNode ? `/groups/new?node=${activeNode.id}` : "/groups/new"}
              className="float-right ml-4 mb-4 text-sm text-zinc-400 hover:text-zinc-100"
            >
              + Start a Group
            </Link>
          )}
          {activeNode && (
            <Link href={`/feed/${activeNode.slug}`} className="inline-block mb-4 text-sm text-amber-500 hover:text-amber-400">
              Photos from {activeNode.name} and everywhere within it →
            </Link>
          )}
          {!activeNode ? (
            <p className="text-sm text-zinc-500">Select a location or genre to see groups.</p>
          ) : groupsLoading ? (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {Array.from({ length: 4 }).map((_, i) => (
                <Skeleton key={i} className="h-20 w-full bg-zinc-900" />
              ))}
            </div>
          ) : groups.length === 0 ? (
            <p className="text-sm text-zinc-500">No groups in this area yet.</p>
          ) : (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {groups.map(group => (
                <GroupCard key={group.id} group={group} accessToken={accessToken} />
              ))}
            </div>
          )}
        </main>
      </div>
    </div>
  )
}
