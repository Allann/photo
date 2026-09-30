import type { NextFetchEvent, NextRequest } from "next/server"
import { auth } from "@/lib/auth"
import { withRequestHost } from "@/lib/request-host"

// Guests hitting these routes are redirected to sign in (see the `authorized` callback in lib/auth.ts).
// The request keeps the browser's host so the sign-in callbackUrl returns to the same host.
export function proxy(req: NextRequest, event: NextFetchEvent) {
  return (auth as unknown as (req: NextRequest, event: NextFetchEvent) => Promise<Response | undefined>)(
    withRequestHost(req),
    event
  )
}

export const config = {
  matcher: ["/dashboard", "/dashboard/:path+", "/post/new", "/account", "/studio", "/studio/:path+", "/admin", "/groups/new"],
}
