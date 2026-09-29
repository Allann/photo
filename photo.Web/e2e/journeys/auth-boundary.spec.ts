import { test, expect } from "../fixtures/public-api"

for (const path of ["/studio", "/studio/share", "/studio/works/w1", "/account", "/dashboard"]) {
  test(`guest is sent to sign in from ${path}, remembering where they were going`, async ({ page, stubApi }) => {
    await stubApi({})
    const signIn = page.waitForRequest(r => new URL(r.url()).pathname === "/signin")

    // /signin then heads for Keycloak, which does not exist in this suite.
    await page.goto(path).catch(() => {})

    const callbackUrl = new URL((await signIn).url()).searchParams.get("callbackUrl") ?? ""
    expect(new URL(callbackUrl, "http://any.test").pathname).toBe(path)
  })
}
