"use client"
import Link from "next/link"
import { usePathname } from "next/navigation"
import { signOut, useSession } from "next-auth/react"
import { memberNavLinks } from "@/components/layout/nav-links"
import { signInPath } from "@/lib/sign-in"

const link = "text-sm text-zinc-400 hover:text-zinc-100 transition-colors"

/**
 * Header for client-rendered public pages. Mirrors the server headers (AuthHeader / PublicHeader)
 * so a signed-in Member sees the same navigation on every page.
 */
export function SiteHeader() {
  const { data: session, status } = useSession()
  const pathname = usePathname()
  // A session whose Keycloak refresh failed counts as signed out.
  const signedIn = status === "authenticated" && !session?.error

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between gap-4">
        <Link href="/" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          TALOVYN
        </Link>
        {signedIn ? (
          <>
            <nav className="flex items-center gap-4 sm:gap-6 overflow-x-auto">
              {memberNavLinks(session?.user?.id, session?.isSiteAdmin).map(l => (
                <Link key={l.href} href={l.href} className={link}>{l.label}</Link>
              ))}
            </nav>
            <button type="button" onClick={() => signOut({ redirectTo: "/" })} className={link}>
              Sign out
            </button>
          </>
        ) : status !== "loading" ? (
          <Link href={signInPath(pathname)} className={link}>
            Sign in
          </Link>
        ) : null}
      </div>
    </header>
  )
}
