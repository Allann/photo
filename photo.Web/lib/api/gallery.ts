import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { GalleryPost } from "../types"

export function useGallery(memberId: string) {
  return useQuery({
    queryKey: ["gallery", memberId],
    queryFn: () => apiGet<GalleryPost[]>(`/members/${memberId}/gallery`),
    enabled: !!memberId,
  })
}
