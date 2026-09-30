"use server"
import { revalidatePath } from "next/cache"
import { auth } from "@/lib/auth"
import type { ActionResult } from "@/lib/actions/works"
import type { Group } from "@/lib/types"

/** A Paid Tier Member starts a Group; they join it as its Group Admin. */
export async function startGroup(name: string, taxonomyNodeIds: string[]): Promise<ActionResult<Group>> {
  const session = await auth()
  if (!session?.accessToken) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/groups`, {
    method: "POST",
    headers: { Authorization: `Bearer ${session.accessToken}`, "Content-Type": "application/json" },
    body: JSON.stringify({ name, taxonomyNodeIds }),
  })
  if (res.status === 403) {
    const detail = (await res.json().catch(() => null)) as { message?: string } | null
    return { ok: false, error: detail?.message ?? "Starting a Group is a Paid Tier feature." }
  }
  if (!res.ok) {
    const text = (await res.text()).replace(/^"|"$/g, "")
    return { ok: false, error: text || `Request failed (${res.status})` }
  }

  revalidatePath("/")
  revalidatePath("/studio")
  return { ok: true, value: (await res.json()) as Group }
}
