"use client"
import { useRouter } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import {
  appointGroupAdmin,
  archiveGroup,
  createGroup,
  createTaxonomyNode,
  dismissGroupAdmin,
  groupMembers,
  linkGroupToNode,
  renameGroup,
  reviewReparentProposal,
} from "@/lib/actions/admin"
import type { ActionResult } from "@/lib/actions/works"
import type { FlatNode } from "@/lib/taxonomy"
import type { AdminGroup, GroupMember, ReparentProposal } from "@/lib/types"

const input = "w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 focus:outline-none focus:border-zinc-500"
const label = "block text-xs text-zinc-400 mb-1"
const primary = "text-sm bg-amber-500 hover:bg-amber-600 disabled:bg-zinc-700 text-zinc-950 font-medium px-3 py-1.5"
const quiet = "text-xs text-zinc-400 hover:text-zinc-100 disabled:text-zinc-600"

function useAction() {
  const router = useRouter()
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function run(action: () => Promise<ActionResult>, after?: () => void) {
    setError(null)
    startTransition(async () => {
      const result = await action()
      if (!result.ok) return setError(result.error)
      after?.()
      router.refresh()
    })
  }

  return { run, error, pending }
}

function ErrorText({ error }: { error: string | null }) {
  return error ? <p role="alert" className="text-xs text-red-400">{error}</p> : null
}

/** "Blue Mountains" → "blue-mountains" */
export function slugify(name: string) {
  return name.toLowerCase().trim().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "")
}

export function AddNodeForm({ nodes }: { nodes: FlatNode[] }) {
  const { run, error, pending } = useAction()
  const [name, setName] = useState("")
  const [slug, setSlug] = useState<string | null>(null)
  const [parentId, setParentId] = useState("")

  function submit(e: FormEvent) {
    e.preventDefault()
    run(() => createTaxonomyNode(name.trim(), slug ?? slugify(name), parentId || null), () => {
      setName("")
      setSlug(null)
    })
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <div>
        <label htmlFor="node-name" className={label}>Name</label>
        <input id="node-name" className={input} value={name} onChange={e => setName(e.target.value)} required />
      </div>
      <div>
        <label htmlFor="node-slug" className={label}>Slug (used in feed URLs, must be unique)</label>
        <input id="node-slug" className={input} value={slug ?? slugify(name)} onChange={e => setSlug(e.target.value)} required />
      </div>
      <div>
        <label htmlFor="node-parent" className={label}>Parent</label>
        <select id="node-parent" className={input} value={parentId} onChange={e => setParentId(e.target.value)}>
          <option value="">None: a new top-level node</option>
          {nodes.map(n => <option key={n.id} value={n.id}>{n.label}</option>)}
        </select>
      </div>
      <ErrorText error={error} />
      <button type="submit" disabled={pending || !name.trim()} className={primary}>
        {pending ? "Adding…" : "Add node"}
      </button>
    </form>
  )
}

export function CreateGroupForm({ nodes }: { nodes: FlatNode[] }) {
  const { run, error, pending } = useAction()
  const [name, setName] = useState("")
  const [threshold, setThreshold] = useState("")
  const [linked, setLinked] = useState<string[]>([])

  function toggle(id: string) {
    setLinked(ids => (ids.includes(id) ? ids.filter(x => x !== id) : [...ids, id]))
  }

  function submit(e: FormEvent) {
    e.preventDefault()
    run(() => createGroup(name.trim(), linked, threshold ? Number(threshold) : null), () => {
      setName("")
      setThreshold("")
      setLinked([])
    })
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <div>
        <label htmlFor="group-name" className={label}>Name</label>
        <input id="group-name" className={input} value={name} onChange={e => setName(e.target.value)} required />
      </div>
      <fieldset>
        <legend className={label}>Taxonomy nodes</legend>
        <div className="max-h-48 overflow-y-auto border border-zinc-800 p-2 space-y-1">
          {nodes.map(n => (
            <label key={n.id} className="flex items-center gap-2 text-sm text-zinc-300" style={{ paddingLeft: n.depth * 16 }}>
              <input type="checkbox" className="accent-amber-500" checked={linked.includes(n.id)} onChange={() => toggle(n.id)} />
              {n.name}
            </label>
          ))}
        </div>
      </fieldset>
      <div>
        <label htmlFor="group-threshold" className={label}>Member threshold (optional)</label>
        <input id="group-threshold" type="number" min={1} className={input} value={threshold} onChange={e => setThreshold(e.target.value)} />
      </div>
      <ErrorText error={error} />
      <button type="submit" disabled={pending || !name.trim() || linked.length === 0} className={primary}>
        {pending ? "Creating…" : "Create Group"}
      </button>
    </form>
  )
}

export function AdminGroupList({ groups, nodes }: { groups: AdminGroup[]; nodes: FlatNode[] }) {
  if (groups.length === 0) return <p className="text-sm text-zinc-500">No Groups yet.</p>
  return (
    <ul className="divide-y divide-zinc-800">
      {groups.map(g => <AdminGroupRow key={g.id} group={g} nodes={nodes} />)}
    </ul>
  )
}

function AdminGroupRow({ group, nodes }: { group: AdminGroup; nodes: FlatNode[] }) {
  const { run, error, pending } = useAction()
  const [confirmArchive, setConfirmArchive] = useState(false)
  const [newName, setNewName] = useState<string | null>(null)
  const [linking, setLinking] = useState<string | null>(null)
  const editable = group.status !== "Archived"
  const unlinked = nodes.filter(n => !group.taxonomyNodeIds.includes(n.id))

  return (
    <li className="py-4 space-y-2">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <div>
          {newName === null ? (
            <>
              <a href={`/groups/${group.id}`} className="text-sm text-zinc-100 hover:text-amber-400">{group.name}</a>
              {editable && (
                <button type="button" onClick={() => setNewName(group.name)} className={`${quiet} ml-2`}>Rename…</button>
              )}
            </>
          ) : (
            <span className="inline-flex flex-wrap items-center gap-2">
              <input
                aria-label={`New name for ${group.name}`}
                value={newName}
                onChange={e => setNewName(e.target.value)}
                className="bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-2 py-1"
              />
              <button
                type="button"
                disabled={pending || !newName.trim()}
                onClick={() => run(() => renameGroup(group.id, newName.trim()), () => setNewName(null))}
                className={quiet}
              >
                Save
              </button>
              <button type="button" onClick={() => setNewName(null)} className={quiet}>Cancel</button>
            </span>
          )}
          <span className="ml-2 text-xs text-zinc-500">
            {group.status} · {group.memberCount} of {group.memberThreshold} members
            {group.dormantSince && ` · Dormant since ${group.dormantSince}`}
            {!group.dormantSince && group.belowThresholdSince && ` · below threshold since ${group.belowThresholdSince}`}
          </span>
        </div>
        {group.status === "Dormant" && (
          confirmArchive ? (
            <span className="flex items-center gap-3 text-xs">
              <span className="text-red-400">Archive for good?</span>
              <button type="button" disabled={pending} onClick={() => run(() => archiveGroup(group.id))} className="text-red-400 hover:text-red-300">
                Archive
              </button>
              <button type="button" onClick={() => setConfirmArchive(false)} className={quiet}>Cancel</button>
            </span>
          ) : (
            <button type="button" onClick={() => setConfirmArchive(true)} className={quiet}>Archive…</button>
          )
        )}
      </div>
      <div className="flex flex-wrap items-center gap-3 text-xs text-zinc-400">
        <span>Group Admins:</span>
        {group.admins.length === 0 && <span className="text-amber-500">none</span>}
        {group.admins.map(a => (
          <span key={a.memberId} className="flex items-center gap-1 border border-zinc-700 px-2 py-0.5">
            {a.alias}
            <button
              type="button"
              disabled={pending}
              onClick={() => run(() => dismissGroupAdmin(group.id, a.memberId))}
              aria-label={`Dismiss ${a.alias} as Group Admin of ${group.name}`}
              className="text-zinc-500 hover:text-red-400"
            >
              ×
            </button>
          </span>
        ))}
        {editable && <AppointAdmin group={group} />}
      </div>
      <div className="flex flex-wrap items-center gap-3 text-xs text-zinc-400">
        <span>Linked to:</span>
        {group.taxonomyNodeIds.map(id => (
          <span key={id} className="border border-zinc-800 px-2 py-0.5">{nodes.find(n => n.id === id)?.label ?? "unknown node"}</span>
        ))}
        {editable && unlinked.length > 0 && (linking === null ? (
          <button type="button" onClick={() => setLinking("")} className={quiet}>+ Link…</button>
        ) : (
          <span className="flex flex-wrap items-center gap-2">
            <select
              aria-label={`Node to link to ${group.name}`}
              value={linking}
              onChange={e => setLinking(e.target.value)}
              className="bg-zinc-900 border border-zinc-700 text-zinc-100 text-xs px-2 py-1"
            >
              <option value="">Choose a node…</option>
              {unlinked.map(n => <option key={n.id} value={n.id}>{n.label}</option>)}
            </select>
            <button
              type="button"
              disabled={pending || !linking}
              onClick={() => run(() => linkGroupToNode(group.id, linking), () => setLinking(null))}
              className={quiet}
            >
              Link
            </button>
            <button type="button" onClick={() => setLinking(null)} className={quiet}>Cancel</button>
          </span>
        ))}
      </div>
      <ErrorText error={error} />
    </li>
  )
}

function AppointAdmin({ group }: { group: AdminGroup }) {
  const { run, error, pending } = useAction()
  const [members, setMembers] = useState<GroupMember[] | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [memberId, setMemberId] = useState("")

  async function open() {
    const result = await groupMembers(group.id)
    if (result.ok) setMembers(result.value)
    else setLoadError(result.error)
  }

  if (!members) {
    return (
      <>
        <button type="button" onClick={open} className={quiet}>+ Appoint…</button>
        <ErrorText error={loadError} />
      </>
    )
  }

  const candidates = members.filter(m => !group.admins.some(a => a.memberId === m.id))
  return (
    <span className="flex flex-wrap items-center gap-2">
      <select
        aria-label={`Member to appoint in ${group.name}`}
        value={memberId}
        onChange={e => setMemberId(e.target.value)}
        className="bg-zinc-900 border border-zinc-700 text-zinc-100 text-xs px-2 py-1"
      >
        <option value="">{candidates.length ? "Choose a Member…" : "No other Members"}</option>
        {candidates.map(m => <option key={m.id} value={m.id}>{m.alias}</option>)}
      </select>
      <button
        type="button"
        disabled={pending || !memberId}
        onClick={() => run(() => appointGroupAdmin(group.id, memberId), () => { setMembers(null); setMemberId("") })}
        className={quiet}
      >
        Appoint
      </button>
      <button type="button" onClick={() => setMembers(null)} className={quiet}>Cancel</button>
      <ErrorText error={error} />
    </span>
  )
}

export function ReparentProposalList({ proposals, nodes }: { proposals: ReparentProposal[]; nodes: FlatNode[] }) {
  if (proposals.length === 0) return <p className="text-sm text-zinc-500">No pending proposals.</p>
  const name = (id: string | null) => (id ? nodes.find(n => n.id === id)?.label ?? "unknown node" : "top level")
  return (
    <ul className="divide-y divide-zinc-800">
      {proposals.map(p => <ProposalRow key={p.id} proposal={p} describe={name} />)}
    </ul>
  )
}

function ProposalRow({ proposal, describe }: { proposal: ReparentProposal; describe: (id: string | null) => string }) {
  const { run, error, pending } = useAction()
  const [notes, setNotes] = useState("")
  return (
    <li className="py-4 space-y-2">
      <p className="text-sm text-zinc-200">
        Move <strong>{describe(proposal.nodeId)}</strong> from {describe(proposal.currentParentId)} to{" "}
        <strong>{describe(proposal.proposedParentId)}</strong>
      </p>
      {proposal.reason && <p className="text-xs text-zinc-500">“{proposal.reason}”</p>}
      <div className="flex flex-wrap items-center gap-3">
        <input
          aria-label="Review notes"
          placeholder="Notes (optional)"
          value={notes}
          onChange={e => setNotes(e.target.value)}
          className="bg-zinc-900 border border-zinc-700 text-zinc-100 text-xs px-2 py-1"
        />
        <button type="button" disabled={pending} onClick={() => run(() => reviewReparentProposal(proposal.id, true, notes))} className={quiet}>
          Approve
        </button>
        <button type="button" disabled={pending} onClick={() => run(() => reviewReparentProposal(proposal.id, false, notes))} className={quiet}>
          Reject
        </button>
      </div>
      <ErrorText error={error} />
    </li>
  )
}
