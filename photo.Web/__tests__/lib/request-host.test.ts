import { describe, it, expect } from "vitest"
import { NextRequest } from "next/server"
import { withRequestHost } from "@/lib/request-host"

// Next hands handlers a URL built from its bind address, whatever host the browser used.
const bound = "http://localhost:3000/api/auth/signin?callbackUrl=%2Fstudio"

describe("withRequestHost", () => {
  it("rebuilds the URL from the Host header the browser sent", () => {
    const req = new NextRequest(bound, { headers: { host: "web-photo.dev.localhost:3000" } })

    expect(withRequestHost(req).url).toBe("http://web-photo.dev.localhost:3000/api/auth/signin?callbackUrl=%2Fstudio")
  })

  it("prefers forwarded host and protocol from a reverse proxy", () => {
    const req = new NextRequest(bound, {
      headers: { host: "localhost:52361", "x-forwarded-host": "photo.example.com", "x-forwarded-proto": "https" },
    })

    expect(withRequestHost(req).nextUrl.origin).toBe("https://photo.example.com")
  })

  it("leaves the request alone when the host already matches", () => {
    const req = new NextRequest(bound, { headers: { host: "localhost:3000" } })

    expect(withRequestHost(req)).toBe(req)
  })
})
