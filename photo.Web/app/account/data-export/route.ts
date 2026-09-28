import { auth } from "@/lib/auth"

// Streams the Member's data export file from the API with their token attached.
export async function GET() {
  const session = await auth()
  if (!session?.accessToken) return new Response(null, { status: 401 })

  const res = await fetch(`${process.env.API_URL}/members/me/data-export/file`, {
    headers: { Authorization: `Bearer ${session.accessToken}` },
    cache: "no-store",
  })
  if (!res.ok || !res.body) return new Response(null, { status: res.status === 200 ? 502 : res.status })

  return new Response(res.body, {
    headers: {
      "Content-Type": "application/json",
      "Content-Disposition": res.headers.get("Content-Disposition") ?? 'attachment; filename="talovyn-data-export.json"',
      "Cache-Control": "no-store",
    },
  })
}
