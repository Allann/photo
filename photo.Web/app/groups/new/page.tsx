import Link from "next/link"
import { requireSession } from "@/lib/require-session"
import { serverApi } from "@/lib/api/server"
import { flattenTaxonomy } from "@/lib/taxonomy"
import { AuthHeader } from "@/components/layout/auth-header"
import { StartGroupForm } from "@/components/start-group-form"
import type { MemberProfile, TaxonomyNode } from "@/lib/types"

// Paid Tier Members start their own Groups and become their Group Admin (ADR-0011).
export default async function StartGroupPage({ searchParams }: { searchParams: Promise<{ node?: string }> }) {
  const { node } = await searchParams
  await requireSession(node ? `/groups/new?node=${encodeURIComponent(node)}` : "/groups/new")
  const me = await serverApi<MemberProfile>("/members/me")
  const tree = (await serverApi<TaxonomyNode[]>("/taxonomy/")) ?? []

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-xl mx-auto px-4 py-8">
        <h1 className="text-lg font-medium text-zinc-100">Start a Group</h1>
        {me?.tier === "Paid" ? (
          <>
            <p className="mt-2 mb-6 text-sm text-zinc-400">
              You&apos;ll join it as its Group Admin. A Group needs 15 Members to stay Active; one that stays below
              that for 90 days goes Dormant.
            </p>
            <StartGroupForm nodes={flattenTaxonomy(tree)} initialNodeId={node} />
          </>
        ) : (
          <div className="mt-4 border border-zinc-800 bg-zinc-900 p-5 text-sm text-zinc-400 space-y-3">
            <p className="text-xs uppercase tracking-wider text-amber-500">Paid Tier</p>
            <p>
              Starting a Group is a Paid Tier feature, because the founder becomes its Group Admin and Group Admins
              must hold the Paid Tier.
            </p>
            <p>
              <Link href="/account" className="text-amber-500 hover:text-amber-400">See your membership →</Link>
            </p>
          </div>
        )}
      </div>
    </div>
  )
}
