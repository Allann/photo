import Link from "next/link"
import { auth } from "@/lib/auth"
import { signInWithKeycloak } from "@/lib/actions/auth"
import { AuthHeader } from "@/components/layout/auth-header"

/** Header for server-rendered public pages: the signed-in header once there is a session. */
export async function PublicHeader() {
  const session = await auth()
  // A session whose Keycloak refresh failed counts as signed out.
  if (session && !session.error) return <AuthHeader />

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href="/" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          TALOVYN
        </Link>
        <form action={signInWithKeycloak}>
          <button type="submit" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Sign in
          </button>
        </form>
      </div>
    </header>
  )
}
