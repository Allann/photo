// Browser calls go through the /backend rewrite in next.config.ts (same origin, no CORS).
const API_URL = "/backend"

function authHeaders(accessToken?: string): Record<string, string> {
  return accessToken ? { Authorization: `Bearer ${accessToken}` } : {}
}

async function parse<T>(res: Response): Promise<T> {
  if (!res.ok) throw new Error(`${res.status}`)
  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export async function apiGet<T>(path: string, accessToken?: string): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    headers: authHeaders(accessToken),
    cache: "no-store",
  })
  return parse<T>(res)
}

export async function apiPost<T>(
  path: string,
  body: unknown,
  accessToken?: string
): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      ...authHeaders(accessToken),
    },
    body: JSON.stringify(body),
  })
  return parse<T>(res)
}

export async function apiDelete(path: string, accessToken: string): Promise<void> {
  const res = await fetch(`${API_URL}${path}`, {
    method: "DELETE",
    headers: authHeaders(accessToken),
  })
  await parse<void>(res)
}

export async function apiPostForm<T>(
  path: string,
  form: FormData,
  accessToken: string
): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    method: "POST",
    headers: authHeaders(accessToken),
    body: form,
  })
  return parse<T>(res)
}
