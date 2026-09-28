"use server"
import { revalidatePath } from "next/cache"
import { auth } from "@/lib/auth"
import type { DataExportStatus, DeletionCost, Post, Series, Work } from "@/lib/types"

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

/** Uploads the next Version of the Member's own Work; it becomes the current Version. */
export async function addVersion(workId: string, form: FormData): Promise<ActionResult<Work>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/works/${workId}/versions`, { method: "POST", headers, body: form })
  if (res.status === 403) return { ok: false, error: "You can only add Versions to your own Works." }
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  revalidatePath(`/studio/works/${workId}`)
  return { ok: true, value: (await res.json()) as Work }
}

/** The cost of deleting a whole Work, or one of its Versions when versionId is given. */
export async function getDeletionCost(workId: string, versionId?: string): Promise<ActionResult<DeletionCost>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const path = versionId ? `/works/${workId}/versions/${versionId}/deletion-cost` : `/works/${workId}/deletion-cost`
  const res = await fetch(`${process.env.API_URL}${path}`, { headers, cache: "no-store" })
  if (!res.ok) return failure(res)
  return { ok: true, value: (await res.json()) as DeletionCost }
}

/**
 * Deletes a whole Work, or one of its Versions when versionId is given, with their Posts.
 * workDeleted is true when the Work is gone (always for a Work; for its only Version).
 */
export async function deleteWorkOrVersion(
  workId: string,
  versionId?: string
): Promise<ActionResult<{ workDeleted: boolean }>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const path = versionId ? `/works/${workId}/versions/${versionId}` : `/works/${workId}`
  const res = await fetch(`${process.env.API_URL}${path}`, { method: "DELETE", headers })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: { workDeleted: res.status === 204 } }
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

/** Posts one Version of the Member's Work (the current Version unless given) to a Group they belong to. */
export async function createPost(
  groupId: string,
  workId: string,
  flags: { ownerApproved: boolean; critiqueRequested: boolean },
  versionId?: string
): Promise<ActionResult<Post>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/groups/${groupId}/posts`, {
    method: "POST",
    headers: { ...headers, "Content-Type": "application/json" },
    body: JSON.stringify({ workId, versionId: versionId ?? null, ...flags }),
  })
  if (res.status === 403) return { ok: false, error: "You can only Post your own Works to Groups you belong to." }
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: (await res.json()) as Post }
}

/** Deletes the Member's own Post. The Work stays in their Studio. */
export async function deletePost(postId: string): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/posts/${postId}`, { method: "DELETE", headers })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: undefined }
}

/** Gives (or revokes) the Member's Appreciation on a Post. Both are idempotent. */
export async function setAppreciation(postId: string, appreciated: boolean): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/posts/${postId}/appreciation`, {
    method: appreciated ? "POST" : "DELETE",
    headers,
  })
  if (!res.ok) return failure(res)

  revalidatePath(`/post/${postId}`)
  return { ok: true, value: undefined }
}

/** Submits the Member's one Critique on a Post that requested Critique. */
export async function submitCritique(
  postId: string,
  critique: { scores: { criterion: string; score: number }[]; text: string }
): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/posts/${postId}/critiques`, {
    method: "POST",
    headers: { ...headers, "Content-Type": "application/json" },
    body: JSON.stringify(critique),
  })
  if (res.status === 409) return { ok: false, error: "You have already Critiqued this Post." }
  if (!res.ok) return failure(res)

  revalidatePath(`/post/${postId}`)
  return { ok: true, value: undefined }
}

/** Exhibits (or un-Exhibits) a Work in the Member Gallery. Free Tier Members may Exhibit up to 10 Works. */
export async function setExhibited(workId: string, exhibited: boolean): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/works/${workId}/exhibited`, {
    method: exhibited ? "PUT" : "DELETE",
    headers,
  })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: undefined }
}

/** Sets the gallery order; workIds must list every Exhibited Work once. */
export async function reorderGallery(workIds: string[]): Promise<ActionResult> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}/members/me/gallery/order`, {
    method: "PUT",
    headers: { ...headers, "Content-Type": "application/json" },
    body: JSON.stringify({ workIds }),
  })
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: undefined }
}

async function sendJson(method: string, path: string, body?: unknown): Promise<ActionResult<Response>> {
  const headers = await authHeader()
  if (!headers) return { ok: false, error: "Please sign in again." }

  const res = await fetch(`${process.env.API_URL}${path}`, {
    method,
    headers: body === undefined ? headers : { ...headers, "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (res.status === 403) {
    const detail = (await res.json().catch(() => null)) as { message?: string } | null
    return { ok: false, error: detail?.message ?? "You can only change your own Series." }
  }
  if (!res.ok) return failure(res)

  revalidatePath("/studio")
  return { ok: true, value: res }
}

/** Creates a Series (Paid Tier). */
export async function createSeries(name: string, description: string): Promise<ActionResult<Series>> {
  const result = await sendJson("POST", "/members/me/series", { name, description })
  return result.ok ? { ok: true, value: (await result.value.json()) as Series } : result
}

/** Renames or re-describes a Series; an empty description clears it. */
export async function updateSeries(seriesId: string, changes: { name?: string; description?: string }): Promise<ActionResult> {
  const result = await sendJson("PATCH", `/series/${seriesId}`, changes)
  return result.ok ? { ok: true, value: undefined } : result
}

/** Sets the Works in a Series, in order. Only Exhibited Works can be included. */
export async function setSeriesWorks(seriesId: string, workIds: string[]): Promise<ActionResult> {
  const result = await sendJson("PUT", `/series/${seriesId}/works`, { workIds })
  return result.ok ? { ok: true, value: undefined } : result
}

/** Sets the order of the Member's Series; seriesIds must list each once. */
export async function reorderSeries(seriesIds: string[]): Promise<ActionResult> {
  const result = await sendJson("PUT", "/members/me/series/order", { seriesIds })
  return result.ok ? { ok: true, value: undefined } : result
}

/** Deletes a Series. Its Works stay Exhibited. */
export async function deleteSeries(seriesId: string): Promise<ActionResult> {
  const result = await sendJson("DELETE", `/series/${seriesId}`)
  return result.ok ? { ok: true, value: undefined } : result
}

/** During the grace period after a Paid Tier lapse, chooses the Exhibited Works to keep (at most 10). */
export async function keepAfterLapse(workIds: string[]): Promise<ActionResult> {
  const result = await sendJson("PUT", "/members/me/gallery/keep", { workIds })
  return result.ok ? { ok: true, value: undefined } : result
}

/** After renewing, re-Exhibits the Works a lapse took out of the gallery. */
export async function restorePreviousGallery(): Promise<ActionResult> {
  const result = await sendJson("POST", "/members/me/gallery/restore")
  return result.ok ? { ok: true, value: undefined } : result
}

/** Reports a Post, or a Critique when critiqueId is given, as inappropriate. */
export async function report(target: { postId: string } | { critiqueId: string }, reason: string): Promise<ActionResult> {
  const path = "critiqueId" in target ? `/critiques/${target.critiqueId}/reports` : `/posts/${target.postId}/reports`
  const result = await sendJson("POST", path, { reason })
  return result.ok ? { ok: true, value: undefined } : result
}

/** Group Admin: pins or unpins a Post at the top of its Group. */
export async function setPinned(groupId: string, postId: string, pinned: boolean): Promise<ActionResult> {
  const result = await sendJson(pinned ? "POST" : "DELETE", `/groups/${groupId}/posts/${postId}/pin`)
  if (result.ok) revalidatePath(`/post/${postId}`)
  return result.ok ? { ok: true, value: undefined } : result
}

/** Group Admin: removes a Post from their Group. */
export async function removePostFromGroup(groupId: string, postId: string): Promise<ActionResult> {
  const result = await sendJson("DELETE", `/admin/groups/${groupId}/posts/${postId}`)
  return result.ok ? { ok: true, value: undefined } : result
}

/** Group Admin: removes an abusive Critique from a Post in their Group. */
export async function removeCritique(groupId: string, postId: string, critiqueId: string): Promise<ActionResult> {
  const result = await sendJson("DELETE", `/admin/groups/${groupId}/posts/${postId}/critiques/${critiqueId}`)
  if (result.ok) revalidatePath(`/post/${postId}`)
  return result.ok ? { ok: true, value: undefined } : result
}

/** Group Admin or Site Admin: marks a Report as dealt with. */
export async function resolveReport(groupId: string, reportId: string, note: string): Promise<ActionResult> {
  const result = await sendJson("POST", `/admin/reports/${reportId}/resolve`, { note })
  if (result.ok) revalidatePath(`/groups/${groupId}/reports`)
  return result.ok ? { ok: true, value: undefined } : result
}

/** Asks for a copy of all the personal data held about the Member; it is generated in the background. */
export async function requestDataExport(): Promise<ActionResult<DataExportStatus>> {
  const result = await sendJson("POST", "/members/me/data-export")
  if (result.ok) revalidatePath("/account")
  return result.ok ? { ok: true, value: (await result.value.json()) as DataExportStatus } : result
}

/**
 * Permanently deletes the Member's account. With keepPosts, their Posts stay in their Groups, anonymised;
 * otherwise every Work, Version, Series and Post goes too.
 */
export async function deleteAccount(keepPosts: boolean): Promise<ActionResult> {
  const result = await sendJson("DELETE", `/members/me${keepPosts ? "?keepPosts=true" : ""}`)
  return result.ok ? { ok: true, value: undefined } : result
}
