import { auth } from "@/lib/auth"

/**
 * Calls the API from a Server Component or Server Action using the signed-in Member's token.
 * Returns null on 401/403/404 so pages can decide between redirect and not-found.
 */
export async function serverApi<T>(path: string, init: RequestInit = {}): Promise<T | null> {
  const session = await auth()
  const res = await fetch(`${process.env.API_URL}${path}`, {
    ...init,
    headers: {
      ...(init.headers ?? {}),
      ...(session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : {}),
    },
    cache: "no-store",
  })
  if (res.status === 401 || res.status === 403 || res.status === 404) return null
  if (!res.ok) throw new Error(`${init.method ?? "GET"} ${path} failed: ${res.status}`)
  if (res.status === 204) return null
  return res.json() as Promise<T>
}
