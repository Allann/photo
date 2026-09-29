import type { JWT } from "next-auth/jwt"

/**
 * Exchanges the Keycloak refresh token for a new access token. Without this the session cookie outlived the
 * access token: the header still showed the Member signed in while every API call answered 401.
 * On failure (the Keycloak session ended) the token carries `error`, which counts as signed out.
 */
export async function refreshAccessToken(token: JWT, fetchImpl: typeof fetch = fetch): Promise<JWT> {
  if (!token.refreshToken) return { ...token, error: "RefreshTokenError" }
  try {
    const response = await fetchImpl(`${process.env.AUTH_KEYCLOAK_ISSUER}/protocol/openid-connect/token`, {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: new URLSearchParams({
        grant_type: "refresh_token",
        client_id: process.env.AUTH_KEYCLOAK_ID!,
        client_secret: process.env.AUTH_KEYCLOAK_SECRET!,
        refresh_token: token.refreshToken,
      }),
    })
    const body = await response.json()
    if (!response.ok) throw new Error(body.error ?? `HTTP ${response.status}`)

    return {
      ...token,
      accessToken: body.access_token,
      expiresAt: Math.floor(Date.now() / 1000) + body.expires_in,
      refreshToken: body.refresh_token ?? token.refreshToken,
      error: undefined,
    }
  } catch {
    return { ...token, error: "RefreshTokenError" }
  }
}
