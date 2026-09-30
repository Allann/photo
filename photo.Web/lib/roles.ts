/**
 * The Keycloak realm roles carried in an access token (`realm_access.roles`). Only for showing or hiding UI:
 * the API checks the signature and enforces the roles itself.
 */
export function realmRoles(accessToken?: string): string[] {
  const payload = accessToken?.split(".")[1]
  if (!payload) return []
  try {
    const base64 = payload.replace(/-/g, "+").replace(/_/g, "/")
    const claims = JSON.parse(atob(base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), "=")))
    const roles = claims?.realm_access?.roles
    return Array.isArray(roles) ? roles.filter((r): r is string => typeof r === "string") : []
  } catch {
    return []
  }
}
