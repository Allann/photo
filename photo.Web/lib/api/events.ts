import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { apiDelete, apiGet, apiPost } from "./client"
import type { GroupEvent, RsvpList } from "../types"

/** A Group's calendar: upcoming Events, soonest first. */
export function useGroupEvents(groupId: string, accessToken?: string) {
  return useQuery({
    queryKey: ["events", groupId, !!accessToken],
    queryFn: () => apiGet<GroupEvent[]>(`/groups/${groupId}/events`, accessToken),
    enabled: !!groupId,
  })
}

/** The full RSVP list with headcount, for the Group's Group Admins. */
export function useRsvpList(eventId: string, accessToken: string, enabled: boolean) {
  return useQuery({
    queryKey: ["rsvps", eventId],
    queryFn: () => apiGet<RsvpList>(`/events/${eventId}/rsvps`, accessToken),
    enabled: !!eventId && enabled,
  })
}

export function useEventActions(groupId: string, accessToken: string) {
  const queryClient = useQueryClient()
  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["events", groupId] })
    queryClient.invalidateQueries({ queryKey: ["rsvps"] })
  }

  const create = useMutation({
    mutationFn: (event: { location: string; startsAt: string; description: string }) =>
      apiPost<GroupEvent>(`/groups/${groupId}/events`, event, accessToken),
    onSuccess: invalidate,
  })
  const cancel = useMutation({
    mutationFn: (eventId: string) => apiDelete(`/groups/${groupId}/events/${eventId}`, accessToken),
    onSuccess: invalidate,
  })
  const rsvp = useMutation({
    mutationFn: ({ eventId, answer }: { eventId: string; answer: "attending" | "not_attending" }) =>
      apiPost<GroupEvent>(`/events/${eventId}/rsvp`, { answer }, accessToken),
    onSuccess: invalidate,
  })

  return { create, cancel, rsvp }
}
