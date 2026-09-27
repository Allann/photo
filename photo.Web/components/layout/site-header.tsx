"use client"
import Link from "next/link"
import { signOut, useSession } from "next-auth/react"

const link = "text-sm text-zinc-400 hover:text-zinc-100 transition-colors"

/**
 * Header for client-rendered public pages. Mirrors the server headers (AuthHeader / PublicHeader)
 * so a signed-in Member sees the same navigation on every page.
 */
export function SiteHeader() {
  const { data: session, status } = useSession()

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between gap-4">
        <Link href={session ? "/dashboard" : "/"} className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          TALOVYN
        </Link>
        {status === "authenticated" ? (
          <>
            <nav className="flex items-center gap-4 sm:gap-6 overflow-x-auto">
              <Link href="/dashboard" className={link}>Feed</Link>
              <Link href="/studio" className={link}>Studio</Link>
              {session.user?.id && <Link href={`/gallery/${session.user.id}`} className={link}>My Gallery</Link>}
              <Link href="/account" className={link}>Account</Link>
            </nav>
            <button type="button" onClick={() => signOut({ redirectTo: "/" })} className={link}>
              Sign out
            </button>
          </>
        ) : status === "unauthenticated" ? (
          <Link href="/api/auth/signin" className={link}>
            Sign in
          </Link>
        ) : null}
      </div>
    </header>
  )
}
