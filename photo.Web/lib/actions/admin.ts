"use server"
import { revalidatePath } from "next/cache"
import { auth } from "@/lib/auth"
import type { ActionResult } from "@/lib/actions/works"
import type { AdminMember, GroupMember } from "@/lib/types"

/** Site Admin calls. The API refuses them unless the caller holds the SiteAdmin role. */
async function send(method: string, path: string, body?: unknown): Promise<ActionResult<Response>> {
  const session = await auth()
  if (!session?.accessToken) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${session.accessToken}`,
      ...(body === undefined ? {} : { "Content-Type": "application/json" }),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (res.status === 403) return { ok: false, error: "Only the Site Admin can do that." }
  if (!res.ok) {
    const text = (await res.text()).replace(/^"|"$/g, "")
    return { ok: false, error: text || `Request failed (${res.status})` }
  }
  return { ok: true, value: res }
}

function done(result: ActionResult<Response>, ...paths: string[]): ActionResult {
  if (!result.ok) return result
  for (const p of ["/admin", ...paths]) revalidatePath(p)
  return { ok: true, value: undefined }
}

/** Adds a taxonomy node; without a parent it becomes a new root. Nodes can never be renamed or deleted. */
export async function createTaxonomyNode(name: string, slug: string, parentId: string | null): Promise<ActionResult> {
  return done(await send("POST", "/admin/taxonomy/nodes", { name, slug, parentId }), "/")
}

export async function createGroup(name: string, taxonomyNodeIds: string[], memberThreshold: number | null): Promise<ActionResult> {
  return done(await send("POST", "/admin/groups", { name, taxonomyNodeIds, memberThreshold }), "/")
}

/** Active and Dormant Groups can be renamed; Archived Groups are read-only. */
export async function renameGroup(groupId: string, name: string): Promise<ActionResult> {
  return done(await send("PATCH", `/admin/groups/${groupId}`, { name }), "/")
}

/** Links one more taxonomy node. Links are permanent: the Group's past Posts roll up through them. */
export async function linkGroupToNode(groupId: string, taxonomyNodeId: string): Promise<ActionResult> {
  return done(await send("POST", `/admin/groups/${groupId}/taxonomy`, { taxonomyNodeId }), "/")
}

/** Only a Dormant Group can be archived; archiving is final. */
export async function archiveGroup(groupId: string): Promise<ActionResult> {
  return done(await send("POST", `/admin/groups/${groupId}/archive`), "/")
}

/** Appoints a Group Admin (Paid Tier Members only, ADR-0010). */
export async function appointGroupAdmin(groupId: string, memberId: string): Promise<ActionResult> {
  return done(await send("PUT", `/admin/groups/${groupId}/admins/${memberId}`))
}

export async function dismissGroupAdmin(groupId: string, memberId: string): Promise<ActionResult> {
  return done(await send("DELETE", `/admin/groups/${groupId}/admins/${memberId}`))
}

/** The Group's Members, to choose a Group Admin from. */
export async function groupMembers(groupId: string): Promise<ActionResult<GroupMember[]>> {
  const result = await send("GET", `/groups/${groupId}/members`)
  return result.ok ? { ok: true, value: (await result.value.json()) as GroupMember[] } : result
}

export async function reviewReparentProposal(proposalId: string, approve: boolean, notes: string): Promise<ActionResult> {
  const verb = approve ? "approve" : "reject"
  return done(await send("POST", `/admin/taxonomy/reparent-proposals/${proposalId}/${verb}`, { notes: notes || null }), "/")
}

/** Members by alias or email; open Paid Tier requests first. Empty search lists the open requests. */
export async function searchMembers(search: string): Promise<ActionResult<AdminMember[]>> {
  const query = search.trim() ? `search=${encodeURIComponent(search.trim())}` : "requested=true"
  const result = await send("GET", `/admin/members?${query}`)
  return result.ok ? { ok: true, value: (await result.value.json()) as AdminMember[] } : result
}

/** Until billing exists the Site Admin grants the Paid Tier by hand; granting closes the Member's request. */
export async function setPaidTier(memberId: string, paid: boolean): Promise<ActionResult> {
  return done(await send(paid ? "PUT" : "DELETE", `/admin/members/${memberId}/paid-tier`))
}

/** Grants or revokes the Site Admin role; it takes effect at the Member's next sign-in. The last one stays. */
export async function setSiteAdmin(memberId: string, grant: boolean): Promise<ActionResult> {
  return done(await send(grant ? "PUT" : "DELETE", `/admin/site-admins/${memberId}`))
}
