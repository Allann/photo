"use client"
import { useRouter } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import { startGroup } from "@/lib/actions/groups"
import { NodeChecklist } from "@/components/node-checklist"
import type { FlatNode } from "@/lib/taxonomy"

/** Name the Group and choose where it sits in the taxonomy; the founder lands on the new Group's page. */
export function StartGroupForm({ nodes, initialNodeId }: { nodes: FlatNode[]; initialNodeId?: string }) {
  const router = useRouter()
  const [name, setName] = useState("")
  const [linked, setLinked] = useState<string[]>(initialNodeId && nodes.some(n => n.id === initialNodeId) ? [initialNodeId] : [])
  const [error, setError] = useState<string | null>(null)
  const [pending, startTransition] = useTransition()

  function submit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    startTransition(async () => {
      const result = await startGroup(name.trim(), linked)
      if (result.ok) router.push(`/groups/${result.value.id}`)
      else setError(result.error)
    })
  }

  return (
    <form onSubmit={submit} className="space-y-4">
      <div>
        <label htmlFor="start-group-name" className="block text-xs text-zinc-400 mb-1">Group name</label>
        <input
          id="start-group-name"
          value={name}
          onChange={e => setName(e.target.value)}
          maxLength={100}
          required
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 focus:outline-none focus:border-zinc-500"
        />
      </div>
      <NodeChecklist nodes={nodes} value={linked} onChange={setLinked} legend="Where it belongs (one or more)" />
      {error && <p role="alert" className="text-sm text-red-400">{error}</p>}
      <button
        type="submit"
        disabled={pending || !name.trim() || linked.length === 0}
        className="text-sm bg-amber-500 hover:bg-amber-600 disabled:bg-zinc-700 text-zinc-950 font-medium px-4 py-2"
      >
        {pending ? "Starting…" : "Start Group"}
      </button>
    </form>
  )
}
