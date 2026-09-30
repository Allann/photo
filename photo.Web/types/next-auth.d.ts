import "next-auth"
import "next-auth/jwt"

declare module "next-auth" {
  interface Session {
    accessToken?: string
    /** Set when the Keycloak session could not be refreshed: treat the Member as signed out. */
    error?: "RefreshTokenError"
    /** The Member holds the SiteAdmin realm role. */
    isSiteAdmin?: boolean
  }
}

declare module "next-auth/jwt" {
  interface JWT {
    accessToken?: string
    refreshToken?: string
    expiresAt?: number
    /** The Keycloak subject, which is the Member id everywhere in Community. */
    memberId?: string
    error?: "RefreshTokenError"
  }
}
