"use client"
import Link from "next/link"
import { useSession } from "next-auth/react"

/** Header for client-rendered public pages; server pages use AuthHeader/PublicHeader instead. */
export function SiteHeader() {
  const { data: session, status } = useSession()

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href={session ? "/dashboard" : "/"} className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          TALOVYN
        </Link>
        {status === "authenticated" ? (
          <nav className="flex items-center gap-6">
            <Link href="/studio" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">Studio</Link>
            <Link href="/account" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">Account</Link>
          </nav>
        ) : status === "unauthenticated" ? (
          <Link href="/api/auth/signin" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Sign in
          </Link>
        ) : null}
      </div>
    </header>
  )
}
