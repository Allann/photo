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

export function useGroups(taxonomyNodeId: string) {
  return useQuery({
    queryKey: ["groups", taxonomyNodeId],
    queryFn: () => apiGet<Group[]>(`/groups?taxonomyNodeId=${taxonomyNodeId}`),
    enabled: !!taxonomyNodeId,
  })
}
