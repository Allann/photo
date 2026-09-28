import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { apiGet, apiPost } from "./client"
import type { ShootInvite } from "../types"

/** A Group's open Shoot Invites, soonest first. */
export function useShootInvites(groupId: string, accessToken?: string) {
  return useQuery({
    queryKey: ["shoot-invites", groupId, !!accessToken],
    queryFn: () => apiGet<ShootInvite[]>(`/groups/${groupId}/shoot-invites`, accessToken),
    enabled: !!groupId,
  })
}

export function useShootInviteActions(groupId: string, accessToken: string) {
  const queryClient = useQueryClient()
  const invalidate = () => queryClient.invalidateQueries({ queryKey: ["shoot-invites", groupId] })

  const make = useMutation({
    mutationFn: (invite: { where: string; on: string; note: string }) =>
      apiPost<ShootInvite>(`/groups/${groupId}/shoot-invites`, invite, accessToken),
    onSuccess: invalidate,
  })
  const answer = useMutation({
    mutationFn: ({ inviteId, coming }: { inviteId: string; coming: boolean }) =>
      apiPost<ShootInvite>(`/shoot-invites/${inviteId}/response`, { coming }, accessToken),
    onSuccess: invalidate,
  })

  return { make, answer }
}
