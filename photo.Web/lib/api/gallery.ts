import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Gallery, GallerySeries } from "../types"

/** A Member Gallery page. With a token the API returns full-resolution image ids. */
export function useGallery(memberId: string, accessToken?: string, enabled = true) {
  return useQuery({
    queryKey: ["gallery", memberId, !!accessToken],
    queryFn: () => apiGet<Gallery>(`/members/${memberId}/gallery?pageSize=100`, accessToken),
    enabled: !!memberId && enabled,
  })
}

/** A Member Gallery's Series, each with its Works in order. */
export function useGallerySeries(memberId: string, accessToken?: string, enabled = true) {
  return useQuery({
    queryKey: ["gallery-series", memberId, !!accessToken],
    queryFn: () => apiGet<GallerySeries[]>(`/members/${memberId}/series`, accessToken),
    enabled: !!memberId && enabled,
  })
}
