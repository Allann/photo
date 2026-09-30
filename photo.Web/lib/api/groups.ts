import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { apiDelete, apiGet, apiPost } from "./client"
import type { Group } from "../types"

export function useGroup(groupId: string, accessToken?: string) {
  return useQuery({
    queryKey: ["group", groupId, !!accessToken],
    queryFn: () => apiGet<Group>(`/groups/${groupId}`, accessToken),
    enabled: !!groupId,
  })
}

export function useMembership(groupId: string, accessToken: string) {
  const queryClient = useQueryClient()
  const invalidate = () => Promise.all([
    queryClient.invalidateQueries({ queryKey: ["group", groupId] }),
    // Group cards in the taxonomy browser show Join / Joined.
    queryClient.invalidateQueries({ queryKey: ["groups"] }),
  ])

  const join = useMutation({
    mutationFn: () => apiPost<void>(`/groups/${groupId}/memberships`, {}, accessToken),
    onSuccess: invalidate,
  })
  const leave = useMutation({
    mutationFn: () => apiDelete(`/groups/${groupId}/memberships/me`, accessToken),
    onSuccess: invalidate,
  })

  return { join, leave }
}
