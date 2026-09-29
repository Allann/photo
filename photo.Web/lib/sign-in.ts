/**
 * Where to send someone who has to sign in, remembering the page they were after. `/signin` goes straight
 * to Keycloak and comes back to `returnTo`, so there is no intermediate "Sign in with Keycloak" page.
 */
export function signInPath(returnTo = "/"): string {
  return `/signin?callbackUrl=${encodeURIComponent(safeReturnPath(returnTo))}`
}

/**
 * Reduces a requested return address to a path on this site. Auth.js hands over absolute URLs (it rebuilds
 * them from the request); anything pointing elsewhere keeps only its path, so sign-in can never become an
 * open redirect.
 */
export function safeReturnPath(raw: string | null | undefined): string {
  if (!raw) return "/"
  try {
    const url = new URL(raw, "http://talovyn.invalid")
    const path = `${url.pathname}${url.search}${url.hash}`
    // Never loop back into sign-in itself.
    return path.startsWith("/signin") || path.startsWith("/api/auth") ? "/" : path
  } catch {
    return "/"
  }
}
