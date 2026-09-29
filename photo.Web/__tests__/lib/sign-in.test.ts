import { describe, expect, it } from "vitest"
import { safeReturnPath, signInPath } from "@/lib/sign-in"

describe("signInPath", () => {
  it("returns to the page the Member asked for", () => {
    expect(signInPath("/studio")).toBe("/signin?callbackUrl=%2Fstudio")
    expect(signInPath("/studio/share?group=abc")).toBe("/signin?callbackUrl=%2Fstudio%2Fshare%3Fgroup%3Dabc")
  })
})

describe("safeReturnPath", () => {
  it("keeps same-site paths with their query", () => {
    expect(safeReturnPath("/studio/works/1?tab=versions")).toBe("/studio/works/1?tab=versions")
  })

  it("reduces the absolute URLs Auth.js sends to their path", () => {
    expect(safeReturnPath("http://web-photo.dev.localhost:3000/studio")).toBe("/studio")
  })

  it("never sends the Member to another site", () => {
    expect(safeReturnPath("https://evil.example/steal")).toBe("/steal")
    expect(safeReturnPath("//evil.example/steal")).toBe("/steal")
  })

  it("falls back to home for nothing, or for sign-in itself", () => {
    expect(safeReturnPath(null)).toBe("/")
    expect(safeReturnPath("")).toBe("/")
    expect(safeReturnPath("/signin?callbackUrl=%2F")).toBe("/")
    expect(safeReturnPath("/api/auth/signin")).toBe("/")
  })
})
