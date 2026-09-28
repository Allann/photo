"use client"
import { useState, type FormEvent } from "react"
import { useEventActions, useGroupEvents, useRsvpList } from "@/lib/api/events"
import type { GroupEvent } from "@/lib/types"

interface Props {
  groupId: string
  accessToken?: string
  isMember: boolean
  canModerate: boolean
}

function formatWhen(iso: string) {
  return new Date(iso).toLocaleString("en-AU", {
    weekday: "short",
    day: "numeric",
    month: "short",
    hour: "numeric",
    minute: "2-digit",
  })
}

/** The Group's formal Events calendar: RSVPs for Members, and create/cancel/headcount for its Group Admins. */
export function GroupEvents({ groupId, accessToken = "", isMember, canModerate }: Props) {
  const { data: events = [] } = useGroupEvents(groupId, accessToken || undefined)
  const actions = useEventActions(groupId, accessToken)

  if (events.length === 0 && !canModerate) return null

  return (
    <section aria-labelledby="events-heading" className="mb-10">
      <h2 id="events-heading" className="text-sm font-medium text-zinc-300 mb-3">Events</h2>
      {events.length === 0 ? (
        <p className="text-sm text-zinc-500">No upcoming Events.</p>
      ) : (
        <ol className="space-y-3">
          {events.map(event => (
            <li key={event.id}>
              <EventItem event={event} isMember={isMember} canModerate={canModerate} accessToken={accessToken} actions={actions} />
            </li>
          ))}
        </ol>
      )}
      {canModerate && <CreateEventForm onCreate={e => actions.create.mutateAsync(e)} />}
    </section>
  )
}

function EventItem({
  event,
  isMember,
  canModerate,
  accessToken,
  actions,
}: {
  event: GroupEvent
  isMember: boolean
  canModerate: boolean
  accessToken: string
  actions: ReturnType<typeof useEventActions>
}) {
  const [showRsvps, setShowRsvps] = useState(false)
  const { data: rsvps } = useRsvpList(event.id, accessToken, canModerate && showRsvps)

  return (
    <div className="bg-zinc-900 border border-zinc-800 p-3 space-y-2">
      <div className="flex flex-wrap justify-between gap-2">
        <p className="text-sm text-zinc-100">
          {formatWhen(event.startsAt)} · {event.location}
        </p>
        <p className="text-xs text-zinc-500">{event.attendingCount} attending</p>
      </div>
      <p className="text-sm text-zinc-400 whitespace-pre-line">{event.description}</p>

      <div className="flex flex-wrap items-center gap-4 text-xs">
        {isMember && (
          <div role="group" aria-label="RSVP" className="flex border border-zinc-800">
            {(["attending", "not_attending"] as const).map(answer => (
              <button
                key={answer}
                type="button"
                aria-pressed={event.myRsvp === answer}
                disabled={actions.rsvp.isPending}
                onClick={() => actions.rsvp.mutate({ eventId: event.id, answer })}
                className={`px-2 py-1 ${event.myRsvp === answer ? "bg-amber-500 text-zinc-950" : "text-zinc-400 hover:text-zinc-200"}`}
              >
                {answer === "attending" ? "Attending" : "Not attending"}
              </button>
            ))}
          </div>
        )}
        {canModerate && (
          <>
            <button type="button" onClick={() => setShowRsvps(s => !s)} className="text-zinc-400 hover:text-zinc-200">
              {showRsvps ? "Hide RSVPs" : "RSVPs"}
            </button>
            <button
              type="button"
              disabled={actions.cancel.isPending}
              onClick={() => actions.cancel.mutate(event.id)}
              className="text-zinc-500 hover:text-red-400"
            >
              Cancel Event
            </button>
          </>
        )}
      </div>

      {showRsvps && rsvps && (
        <div className="text-xs text-zinc-400">
          <p className="text-zinc-300">Headcount: {rsvps.headcount}</p>
          <ul className="mt-1">
            {rsvps.rsvps.map(r => (
              <li key={r.memberId}>
                {r.alias} — {r.answer === "attending" ? "attending" : "not attending"}
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  )
}

function CreateEventForm({ onCreate }: { onCreate: (e: { location: string; startsAt: string; description: string }) => Promise<unknown> }) {
  const [location, setLocation] = useState("")
  const [startsAt, setStartsAt] = useState("")
  const [description, setDescription] = useState("")
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setSaving(true)
    setError(null)
    try {
      await onCreate({ location, startsAt: new Date(startsAt).toISOString(), description })
      setLocation("")
      setStartsAt("")
      setDescription("")
    } catch {
      setError("The Event could not be created. Check it starts in the future.")
    } finally {
      setSaving(false)
    }
  }

  const input = "bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-2 py-1 focus:outline-none focus:border-zinc-500"
  return (
    <form onSubmit={submit} aria-label="New Event" className="mt-4 grid gap-2 sm:grid-cols-2">
      <input aria-label="Event location" placeholder="Location" value={location} onChange={e => setLocation(e.target.value)} maxLength={200} className={input} />
      <input aria-label="Event date and time" type="datetime-local" value={startsAt} onChange={e => setStartsAt(e.target.value)} className={input} />
      <textarea aria-label="Event description" placeholder="What's on?" value={description} onChange={e => setDescription(e.target.value)} maxLength={2000} rows={2} className={`${input} sm:col-span-2 resize-none`} />
      <div className="sm:col-span-2 flex items-center gap-3">
        <button type="submit" disabled={saving || !location.trim() || !startsAt || !description.trim()} className="text-sm text-amber-500 hover:text-amber-400 disabled:text-zinc-600">
          {saving ? "Creating…" : "Create Event"}
        </button>
        {error && <p role="alert" className="text-xs text-red-400">{error}</p>}
      </div>
    </form>
  )
}
