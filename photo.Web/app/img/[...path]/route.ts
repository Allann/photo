import { auth } from "@/lib/auth"

// Proxies image requests to the API so the signed-in Member's token is attached.
// <img> tags cannot send a bearer token, and the API decides the tier from it.
export async function GET(_req: Request, { params }: { params: Promise<{ path: string[] }> }) {
  const { path } = await params
  const session = await auth()
  const res = await fetch(`${process.env.API_URL}/images/${path.map(encodeURIComponent).join("/")}`, {
    headers: session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : {},
    cache: "no-store",
  })
  if (!res.ok || !res.body) return new Response(null, { status: res.status === 200 ? 502 : res.status })
  return new Response(res.body, {
    headers: {
      "Content-Type": res.headers.get("Content-Type") ?? "image/jpeg",
      "Cache-Control": res.headers.get("Cache-Control") ?? "private, max-age=300",
    },
  })
}
