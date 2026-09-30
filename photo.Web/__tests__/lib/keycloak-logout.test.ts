import { beforeEach, describe, expect, it, vi } from "vitest"
import { endKeycloakSession } from "@/lib/keycloak-logout"

describe("endKeycloakSession", () => {
  beforeEach(() => {
    process.env.AUTH_KEYCLOAK_ISSUER = "http://kc.test/realms/photo"
    process.env.AUTH_KEYCLOAK_ID = "photo-web"
    process.env.AUTH_KEYCLOAK_SECRET = "secret"
  })

  it("posts the refresh token to Keycloak's logout endpoint", async () => {
    const fetchImpl = vi.fn(async () => new Response(null, { status: 204 }))

    await endKeycloakSession({ refreshToken: "rt-1" }, fetchImpl)

    const [url, init] = fetchImpl.mock.calls[0] as unknown as [string, RequestInit]
    expect(url).toBe("http://kc.test/realms/photo/protocol/openid-connect/logout")
    expect(init.method).toBe("POST")
    const body = init.body as URLSearchParams
    expect(body.get("refresh_token")).toBe("rt-1")
    expect(body.get("client_id")).toBe("photo-web")
    expect(body.get("client_secret")).toBe("secret")
  })

  it("does nothing without a refresh token", async () => {
    const fetchImpl = vi.fn()

    await endKeycloakSession({}, fetchImpl)
    await endKeycloakSession(null, fetchImpl)

    expect(fetchImpl).not.toHaveBeenCalled()
  })

  it("does not throw when Keycloak is unreachable", async () => {
    const fetchImpl = vi.fn(async () => { throw new TypeError("fetch failed") })

    await expect(endKeycloakSession({ refreshToken: "rt-1" }, fetchImpl)).resolves.toBeUndefined()
  })
})
