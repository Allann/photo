import { NextRequest } from "next/server"

/**
 * Next builds `req.url` from the address the server listens on (always `localhost:3000` in dev),
 * not from the host the browser used. Auth.js derives its callback URL and cookie-bound redirects
 * from `req.url`, so a sign-in started on `web-photo.dev.localhost:3000` was sent back to
 * `localhost:3000`, where its PKCE/CSRF cookies do not exist. Rebuild the URL from the forwarded
 * or Host header so every redirect returns to the host that started the flow.
 */
export function withRequestHost(req: NextRequest): NextRequest {
  const host = req.headers.get("x-forwarded-host") ?? req.headers.get("host")
  if (!host) return req

  const proto = req.headers.get("x-forwarded-proto") ?? req.nextUrl.protocol.replace(/:$/, "")
  const origin = `${proto}://${host}`
  if (origin === req.nextUrl.origin) return req

  return new NextRequest(req.nextUrl.href.replace(req.nextUrl.origin, origin), req)
}
