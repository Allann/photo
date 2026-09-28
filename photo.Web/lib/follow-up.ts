import type { FollowUpEntry, FollowUpThread } from "@/lib/types"

/** Posts in the thread that still exist, oldest Version first. */
export function livePosts(thread: FollowUpThread): FollowUpEntry[] {
  return thread.posts.filter(p => !p.removed && p.postId !== null)
}

/** The nearest surviving Post before the given one, if any. */
export function previousPost(thread: FollowUpThread, postId: string): FollowUpEntry | undefined {
  const live = livePosts(thread)
  const index = live.findIndex(p => p.postId === postId)
  return index > 0 ? live[index - 1] : undefined
}

/**
 * What the before/after compare can show against the given Post: only on the latest Post of a thread with
 * at least two surviving Versions. Previous is the default; Initial is the earliest surviving Version.
 */
export function compareTargets(
  thread: FollowUpThread,
  postId: string
): { previous: FollowUpEntry; initial: FollowUpEntry; sameVersion: boolean } | null {
  if (postId !== thread.latestPostId) return null
  const earlier = livePosts(thread).filter(p => p.postId !== postId)
  if (earlier.length === 0) return null
  const previous = earlier[earlier.length - 1]
  const initial = earlier[0]
  return { previous, initial, sameVersion: previous.postId === initial.postId }
}
