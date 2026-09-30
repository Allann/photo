import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { TaxonomyNode, Group } from "../types"

export function useTaxonomyTree() {
  return useQuery({
    queryKey: ["taxonomy"],
    queryFn: () => apiGet<TaxonomyNode[]>("/taxonomy/"),
  })
}

export function useTaxonomyNode(slug: string) {
  return useQuery({
    queryKey: ["taxonomy", slug],
    queryFn: () => apiGet<TaxonomyNode>(`/taxonomy/${slug}`),
    enabled: !!slug,
  })
}

/** With an access token each Group carries `isMember` for the signed-in Member. */
export function useGroups(taxonomyNodeId: string, accessToken?: string) {
  return useQuery({
    queryKey: ["groups", taxonomyNodeId, !!accessToken],
    queryFn: () => apiGet<Group[]>(`/groups?taxonomyNodeId=${taxonomyNodeId}`, accessToken),
    enabled: !!taxonomyNodeId,
  })
}
