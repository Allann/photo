import Link from "next/link"
import { auth, signOut } from "@/lib/auth"
import { Button } from "@/components/ui/button"

export async function AuthHeader() {
  const session = await auth()

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href="/dashboard" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          TALOVYN
        </Link>
        <nav className="flex items-center gap-4 sm:gap-6 overflow-x-auto">
          <Link href="/dashboard" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Feed
          </Link>
          <Link href="/studio" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Studio
          </Link>
          {session?.user?.id && (
            <Link
              href={`/gallery/${session.user.id}`}
              className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors"
            >
              My Gallery
            </Link>
          )}
          <Link href="/account" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Account
          </Link>
        </nav>
        <form
          action={async () => {
            "use server"
            await signOut({ redirectTo: "/" })
          }}
        >
          <Button variant="ghost" size="sm" type="submit" className="text-zinc-400 hover:text-zinc-100">
            Sign out
          </Button>
        </form>
      </div>
    </header>
  )
}
