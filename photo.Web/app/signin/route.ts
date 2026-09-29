import { signIn } from "@/lib/auth"
import { safeReturnPath } from "@/lib/sign-in"

/**
 * Starts Keycloak sign-in directly and returns to `callbackUrl` afterwards. Auth.js sends guests here
 * (`pages.signIn`), as do pages that find the session has run out.
 */
export async function GET(request: Request) {
  const callbackUrl = new URL(request.url).searchParams.get("callbackUrl")
  await signIn("keycloak", { redirectTo: safeReturnPath(callbackUrl) })
}
