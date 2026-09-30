import { describe, expect, it } from "vitest"
import { realmRoles } from "@/lib/roles"

const jwt = (claims: object) =>
  ["header", Buffer.from(JSON.stringify(claims)).toString("base64url"), "signature"].join(".")

describe("realmRoles", () => {
  it("reads the realm roles from the access token", () => {
    expect(realmRoles(jwt({ realm_access: { roles: ["Member", "SiteAdmin"] } }))).toEqual(["Member", "SiteAdmin"])
  })

  it("is empty without a token, without realm roles, or for a malformed token", () => {
    expect(realmRoles(undefined)).toEqual([])
    expect(realmRoles(jwt({ sub: "m1" }))).toEqual([])
    expect(realmRoles("not-a-jwt")).toEqual([])
    expect(realmRoles("a.%%%.c")).toEqual([])
  })
})
