import { beforeEach, describe, expect, it, vi } from "vitest"
import { refreshAccessToken } from "@/lib/keycloak-refresh"

const expired = { accessToken: "old", refreshToken: "rt-1", expiresAt: 0, sub: "member-1" }

function tokenEndpoint(status: number, body: object) {
  return vi.fn(async () => new Response(JSON.stringify(body), { status }))
}

describe("refreshAccessToken", () => {
  beforeEach(() => {
    process.env.AUTH_KEYCLOAK_ISSUER = "http://kc.test/realms/photo"
    process.env.AUTH_KEYCLOAK_ID = "photo-web"
    process.env.AUTH_KEYCLOAK_SECRET = "secret"
  })

  it("swaps the refresh token for a new access token and expiry", async () => {
    const fetchImpl = tokenEndpoint(200, { access_token: "new", expires_in: 300, refresh_token: "rt-2" })
    const before = Math.floor(Date.now() / 1000)

    const token = await refreshAccessToken(expired, fetchImpl)

    expect(token).toMatchObject({ accessToken: "new", refreshToken: "rt-2", sub: "member-1", error: undefined })
    expect(token.expiresAt).toBeGreaterThanOrEqual(before + 300)
    const [url, init] = fetchImpl.mock.calls[0] as unknown as [string, RequestInit]
    expect(url).toBe("http://kc.test/realms/photo/protocol/openid-connect/token")
    const body = init.body as URLSearchParams
    expect(body.get("grant_type")).toBe("refresh_token")
    expect(body.get("refresh_token")).toBe("rt-1")
    expect(body.get("client_id")).toBe("photo-web")
  })

  it("marks the session signed out when Keycloak refuses (the session ended)", async () => {
    const token = await refreshAccessToken(expired, tokenEndpoint(400, { error: "invalid_grant" }))

    expect(token.error).toBe("RefreshTokenError")
  })

  it("marks the session signed out when Keycloak is unreachable", async () => {
    const token = await refreshAccessToken(expired, vi.fn(async () => { throw new TypeError("fetch failed") }))

    expect(token.error).toBe("RefreshTokenError")
  })

  it("keeps the old refresh token when Keycloak does not rotate it", async () => {
    const token = await refreshAccessToken(expired, tokenEndpoint(200, { access_token: "new", expires_in: 300 }))

    expect(token.refreshToken).toBe("rt-1")
  })
})
