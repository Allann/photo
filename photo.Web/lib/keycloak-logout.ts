import type { JWT } from "next-auth/jwt"

/**
 * Ends the Keycloak session behind the refresh token. Signing out only deletes the Auth.js cookie; without this
 * Keycloak's own session survives and the next Sign in completes silently as the same Member.
 * Best effort: the local sign-out never waits on Keycloak being reachable.
 */
export async function endKeycloakSession(token: JWT | null | undefined, fetchImpl: typeof fetch = fetch): Promise<void> {
  if (!token?.refreshToken) return
  try {
    await fetchImpl(`${process.env.AUTH_KEYCLOAK_ISSUER}/protocol/openid-connect/logout`, {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: new URLSearchParams({
        client_id: process.env.AUTH_KEYCLOAK_ID!,
        client_secret: process.env.AUTH_KEYCLOAK_SECRET!,
        refresh_token: token.refreshToken,
      }),
    })
  } catch {
    // Keycloak unreachable: the Member is still signed out locally.
  }
}
