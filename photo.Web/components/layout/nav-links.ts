/** The signed-in navigation, shared by the server (AuthHeader) and client (SiteHeader) headers. */
export function memberNavLinks(memberId?: string): { href: string; label: string }[] {
  return [
    { href: "/", label: "Explore" },
    { href: "/dashboard", label: "Feed" },
    { href: "/studio", label: "Studio" },
    ...(memberId ? [{ href: `/gallery/${memberId}`, label: "My Gallery" }] : []),
    { href: "/account", label: "Account" },
  ]
}
