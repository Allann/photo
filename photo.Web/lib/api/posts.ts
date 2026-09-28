import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Post, TaxonomyFeed } from "../types"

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

/** A page of a taxonomy node's rolled-up feed: Posts from every Group at or below the node. */
export function useTaxonomyFeed(slug: string, page: number, accessToken?: string, enabled = true) {
  return useQuery({
    queryKey: ["taxonomy-feed", slug, page, !!accessToken],
    queryFn: () => apiGet<TaxonomyFeed>(`/taxonomy/${slug}/feed?page=${page}&pageSize=24`, accessToken),
    enabled: !!slug && enabled,
  })
}
