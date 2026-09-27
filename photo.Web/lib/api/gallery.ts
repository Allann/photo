import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Gallery } from "../types"

/** A Member Gallery page. With a token the API returns full-resolution image ids. */
export function useGallery(memberId: string, accessToken?: string, enabled = true) {
  return useQuery({
    queryKey: ["gallery", memberId, !!accessToken],
    queryFn: () => apiGet<Gallery>(`/members/${memberId}/gallery?pageSize=100`, accessToken),
    enabled: !!memberId && enabled,
  })
}
