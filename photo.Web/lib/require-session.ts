import { redirect } from "next/navigation"
import type { Session } from "next-auth"
import { auth } from "@/lib/auth"
import { signInPath } from "@/lib/sign-in"

/** For protected Server Components: the live session, or off to sign in and back to `returnTo`. */
export async function requireSession(returnTo: string): Promise<Session> {
  const session = await auth()
  if (!session || session.error) redirect(signInPath(returnTo))
  return session
}
