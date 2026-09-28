"use client"
import { useState, type FormEvent } from "react"
import { useShootInviteActions, useShootInvites } from "@/lib/api/shoot-invites"

interface Props {
  groupId: string
  accessToken?: string
  isMember: boolean
}

function formatDay(on: string) {
  return new Date(`${on}T00:00:00`).toLocaleDateString("en-AU", { weekday: "short", day: "numeric", month: "short" })
}

/** Informal Shoot Invites: any Member can suggest a place and day, and others say whether they're coming. */
export function ShootInvites({ groupId, accessToken = "", isMember }: Props) {
  const { data: invites = [] } = useShootInvites(groupId, accessToken || undefined)
  const { make, answer } = useShootInviteActions(groupId, accessToken)

  if (invites.length === 0 && !isMember) return null

  return (
    <section aria-labelledby="shoot-invites-heading" className="mb-10">
      <h2 id="shoot-invites-heading" className="text-sm font-medium text-zinc-300 mb-1">Shoot Invites</h2>
      <p className="text-xs text-zinc-500 mb-3">Informal — anyone in the Group can suggest a shoot.</p>

      {invites.length > 0 && (
        <ul className="space-y-2">
          {invites.map(invite => (
            <li key={invite.inviteId} className="border border-dashed border-zinc-800 p-3 space-y-1">
              <p className="text-sm text-zinc-200">
                {invite.where} · {formatDay(invite.on)}
                <span className="text-zinc-500"> — from {invite.hostAlias}</span>
              </p>
              {invite.note && <p className="text-sm text-zinc-400">{invite.note}</p>}
              <p className="text-xs text-zinc-500">
                {invite.coming.length === 0 ? "No one's said they're coming yet." : `Coming: ${invite.coming.join(", ")}`}
              </p>
              {isMember && (
                <div className="flex items-center gap-3 text-xs pt-1">
                  <span className="text-zinc-500">Coming?</span>
                  {[true, false].map(coming => (
                    <button
                      key={String(coming)}
                      type="button"
                      aria-pressed={invite.amComing === coming}
                      disabled={answer.isPending}
                      onClick={() => answer.mutate({ inviteId: invite.inviteId, coming })}
                      className={invite.amComing === coming ? "text-amber-500" : "text-zinc-400 hover:text-zinc-200"}
                    >
                      {coming ? "Yes" : "No"}
                    </button>
                  ))}
                </div>
              )}
            </li>
          ))}
        </ul>
      )}

      {isMember && <MakeInviteForm onMake={i => make.mutateAsync(i)} />}
    </section>
  )
}

function MakeInviteForm({ onMake }: { onMake: (i: { where: string; on: string; note: string }) => Promise<unknown> }) {
  const [where, setWhere] = useState("")
  const [on, setOn] = useState("")
  const [note, setNote] = useState("")
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setSaving(true)
    setError(null)
    try {
      await onMake({ where, on, note })
      setWhere("")
      setOn("")
      setNote("")
    } catch {
      setError("That Shoot Invite could not be made. Check the day hasn't passed.")
    } finally {
      setSaving(false)
    }
  }

  const input = "bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-2 py-1 focus:outline-none focus:border-zinc-500"
  return (
    <form onSubmit={submit} aria-label="Suggest a shoot" className="mt-3 flex flex-col sm:flex-row gap-2">
      <input aria-label="Where" placeholder="Where?" value={where} onChange={e => setWhere(e.target.value)} maxLength={200} className={`${input} flex-1`} />
      <input aria-label="Day" type="date" value={on} onChange={e => setOn(e.target.value)} className={input} />
      <input aria-label="Note" placeholder="Note (optional)" value={note} onChange={e => setNote(e.target.value)} maxLength={500} className={`${input} flex-1`} />
      <button type="submit" disabled={saving || !where.trim() || !on} className="text-sm text-amber-500 hover:text-amber-400 disabled:text-zinc-600 px-2">
        {saving ? "Posting…" : "Suggest a shoot"}
      </button>
      {error && <p role="alert" className="text-xs text-red-400">{error}</p>}
    </form>
  )
}
