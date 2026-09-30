import { notFound } from "next/navigation"
import { requireSession } from "@/lib/require-session"
import { serverApi } from "@/lib/api/server"
import { flattenTaxonomy } from "@/lib/taxonomy"
import { AuthHeader } from "@/components/layout/auth-header"
import { AddNodeForm, AdminGroupList, CreateGroupForm, PaidTierPanel, ReparentProposalList, SiteAdminsPanel } from "@/components/admin-console"
import type { AdminGroup, AdminMember, ReparentProposal, SiteAdmin, TaxonomyNode } from "@/lib/types"

const section = "border border-zinc-800 bg-zinc-900/40 p-5"
const heading = "text-sm font-medium text-zinc-100 mb-1"

// The Site Admin console: taxonomy, Groups, Group Admins and reparent proposals. Everyone else gets a 404.
export default async function AdminPage() {
  const session = await requireSession("/admin")
  if (!session.isSiteAdmin) notFound()

  const groups = await serverApi<AdminGroup[]>("/admin/groups")
  if (!groups) notFound()
  const tree = (await serverApi<TaxonomyNode[]>("/taxonomy/")) ?? []
  const proposals = (await serverApi<ReparentProposal[]>("/admin/taxonomy/reparent-proposals")) ?? []
  const requests = (await serverApi<AdminMember[]>("/admin/members?requested=true")) ?? []
  const siteAdmins = (await serverApi<SiteAdmin[]>("/admin/site-admins")) ?? []
  const nodes = flattenTaxonomy(tree)

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-6xl mx-auto px-4 py-8 space-y-8">
        <h1 className="text-lg font-medium text-zinc-100">Site Admin</h1>

        <div className="grid gap-8 md:grid-cols-2">
          <section className={section}>
            <h2 className={heading}>Add a taxonomy node</h2>
            <p className="text-xs text-zinc-500 mb-4">Nodes are permanent: they can never be renamed or deleted, only moved by an approved proposal.</p>
            <AddNodeForm nodes={nodes} />
          </section>

          <section className={section}>
            <h2 className={heading}>Create a Group</h2>
            <p className="text-xs text-zinc-500 mb-4">Link it to one or more nodes; it appears under each of them on the home page.</p>
            <CreateGroupForm nodes={nodes} />
          </section>
        </div>

        <section className={section}>
          <h2 className={heading}>Groups</h2>
          <p className="text-xs text-zinc-500 mb-4">Groups without a Group Admin are listed first. Links to nodes are permanent. Only Dormant Groups can be archived.</p>
          <AdminGroupList groups={groups} nodes={nodes} />
        </section>

        <section className={section}>
          <h2 className={heading}>Paid Tier</h2>
          <p className="text-xs text-zinc-500 mb-4">No billing yet: grant the Paid Tier by hand. Open requests are listed first.</p>
          <PaidTierPanel requests={requests} />
        </section>

        <section className={section}>
          <h2 className={heading}>Site Admins</h2>
          <SiteAdminsPanel admins={siteAdmins} />
        </section>

        <section className={section}>
          <h2 className={heading}>Reparent proposals</h2>
          <ReparentProposalList proposals={proposals} nodes={nodes} />
        </section>
      </div>
    </div>
  )
}
