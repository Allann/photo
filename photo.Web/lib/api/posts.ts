import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Post } from "../types"

export function usePosts(groupSlug: string) {
  return useQuery({
    queryKey: ["posts", groupSlug],
    queryFn: () => apiGet<Post[]>(`/groups/${groupSlug}/posts`),
    enabled: !!groupSlug,
  })
}

export function useDashboardFeed(accessToken: string) {
  return useQuery({
    queryKey: ["posts", "dashboard"],
    queryFn: () => apiGet<Post[]>("/posts/feed", accessToken),
    enabled: !!accessToken,
  })
}
