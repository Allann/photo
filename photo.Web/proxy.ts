export { auth as proxy } from "@/lib/auth"

export const config = {
  matcher: ["/dashboard", "/dashboard/:path+", "/post", "/post/:path+"],
}
