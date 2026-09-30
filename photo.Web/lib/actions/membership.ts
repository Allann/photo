"use server"
import { revalidatePath } from "next/cache"
import { auth } from "@/lib/auth"
import type { ActionResult } from "@/lib/actions/works"
import type { MemberProfile } from "@/lib/types"

/** A Free Tier Member asks the Site Admin for the Paid Tier (no billing yet, ADR-0005). */
export async function requestPaidTier(): Promise<ActionResult<MemberProfile>> {
  const session = await auth()
  if (!session?.accessToken) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/members/me/paid-tier-request`, {
    method: "POST",
    headers: { Authorization: `Bearer ${session.accessToken}` },
  })
  if (!res.ok) {
    const text = (await res.text()).replace(/^"|"$/g, "")
    return { ok: false, error: text || `Request failed (${res.status})` }
  }
  revalidatePath("/account")
  return { ok: true, value: (await res.json()) as MemberProfile }
}
