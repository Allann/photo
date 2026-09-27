"use server"
import { revalidatePath } from "next/cache"
import { auth } from "@/lib/auth"
import type { Work } from "@/lib/types"

export type ActionResult<T = void> = { ok: true; value: T } | { ok: false; error: string }

async function authHeader(): Promise<Record<string, string> | null> {
  const session = await auth()
  return session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : null
}

async function failure(res: Response): Promise<{ ok: false; error: string }> {
  const text = (await res.text()).replace(/^"|"$/g, "")
  return { ok: false, error: text || `Request failed (${res.status})` }
}

/** Shares a photo as a new Work (Version 1). */
export async function shareWork(form: FormData): Promise<ActionResult<Work>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/works`, { method: "POST", headers, body: form })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: (await res.json()) as Work }
}

export async function updateShootingContext(workId: string, shootingContext: string): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/works/${workId}`, {
    method: "PATCH",
    headers: { ...headers, "Content-Type": "application/json" },
    body: JSON.stringify({ shootingContext }),
  })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: undefined }
}
