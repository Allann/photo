import Link from "next/link"
import { signIn } from "@/lib/auth"

export async function PublicHeader() {
  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href="/" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          APCP
        </Link>
        <form
          action={async () => {
            "use server"
            await signIn("keycloak")
          }}
        >
          <button type="submit" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Sign in
          </button>
        </form>
      </div>
    </header>
  )
}
