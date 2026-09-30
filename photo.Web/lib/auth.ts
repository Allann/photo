import NextAuth from "next-auth"
import Keycloak from "next-auth/providers/keycloak"
import { endKeycloakSession } from "@/lib/keycloak-logout"
import { refreshAccessToken } from "@/lib/keycloak-refresh"
import { realmRoles } from "@/lib/roles"

/** Refresh this long before Keycloak's access token (5 minutes by default) actually expires. */
const EXPIRY_MARGIN_SECONDS = 30

export const { handlers, auth, signIn, signOut } = NextAuth({
  providers: [
    Keycloak({
      clientId: process.env.AUTH_KEYCLOAK_ID!,
      clientSecret: process.env.AUTH_KEYCLOAK_SECRET!,
      issuer: process.env.AUTH_KEYCLOAK_ISSUER!,
    }),
  ],
  // Guests go straight to Keycloak and come back to the page they asked for (app/signin/route.ts).
  pages: { signIn: "/signin" },
  events: {
    async signOut(message) {
      if ("token" in message) await endKeycloakSession(message.token)
    },
  },
  callbacks: {
    // Routes matched by proxy.ts require a live session; guests are redirected to sign in.
    authorized({ auth }) {
      return !!auth && !auth.error
    },
    async jwt({ token, account }) {
      if (account) {
        return {
          ...token,
          accessToken: account.access_token,
          refreshToken: account.refresh_token,
          expiresAt: account.expires_at,
          // Keycloak's subject is the Member id. token.sub is not: without a database adapter Auth.js makes up its own.
          memberId: account.providerAccountId,
          error: undefined,
        }
      }
      if (!token.expiresAt || Date.now() < (token.expiresAt - EXPIRY_MARGIN_SECONDS) * 1000) return token
      return refreshAccessToken(token)
    },
    async session({ session, token }) {
      session.accessToken = token.error ? undefined : token.accessToken
      session.error = token.error
      // Shows the Site Admin console; the API enforces the role on every /admin call.
      session.isSiteAdmin = !token.error && realmRoles(token.accessToken).includes("SiteAdmin")
      // Pages link to /gallery/{id} and recognise the Member's own Posts and Critiques with it.
      if (token.memberId) {
        session.user.id = token.memberId
      }
      return session
    },
  },
})
