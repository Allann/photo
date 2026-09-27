import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Post } from "../types"

/** Posts in a Group. Guests receive Owner Approved Posts only. */
export function usePosts(groupId: string, accessToken?: string, enabled = true) {
  return useQuery({
    queryKey: ["posts", groupId, !!accessToken],
    queryFn: () => apiGet<Post[]>(`/groups/${groupId}/posts`, accessToken),
    enabled: !!groupId && enabled,
  })
}

export function useDashboardFeed(accessToken: string) {
  return useQuery({
    queryKey: ["posts", "dashboard"],
    queryFn: () => apiGet<Post[]>("/posts/feed", accessToken),
    enabled: !!accessToken,
  })
}
