import { test, expect, type APIRequestContext, type Page } from "@playwright/test"

/**
 * Full-stack: real Keycloak, NextAuth, API and database. Runs against an already running AppHost
 * (`npm run test:e2e:fullstack`), never in the stubbed suite.
 *
 * Sign-in must work from every host the web is reached on: the Aspire dashboard links
 * web-photo.dev.localhost:3000, people also type localhost:3000. The PKCE/state cookies are
 * host-bound, so Keycloak must send the browser back to the host that started the sign-in.
 */
const hosts = (process.env.E2E_WEB_HOSTS ?? "http://localhost:3000,http://web-photo.dev.localhost:3000")
  .split(",")
  .map(h => h.trim())
  .filter(Boolean)
const registerVia = process.env.E2E_REGISTER_URL ?? "http://localhost:3000"

async function newMember(request: APIRequestContext) {
  const id = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`
  const member = { email: `e2e-${id}@example.com`, alias: `E2E${id}`, password: "P@ssword1!" }
  // Keycloak self-registration is off; Members are created through the API (via the web's /backend rewrite).
  // Node cannot resolve *.localhost names (Chromium can), so registration always goes via localhost.
  const registered = await request.post(`${registerVia}/backend/auth/register`, { data: member })
  expect(registered.status(), await registered.text()).toBe(201)
  return member
}

async function keycloakLogin(page: Page, member: { email: string; password: string }) {
  await page.locator("#username").fill(member.email)
  await page.locator("#password").fill(member.password)
  await page.locator("#kc-login").click()
}

/** What a signed-in Member must see in the header on any page. */
async function expectSignedInHeader(page: Page) {
  const banner = page.getByRole("banner")
  await expect(banner.getByRole("link", { name: "Studio" })).toBeVisible()
  await expect(banner.getByRole("link", { name: "Account" })).toBeVisible()
  await expect(banner.getByRole("button", { name: "Sign out" })).toBeVisible()
  await expect(banner.getByText("Sign in", { exact: true })).toHaveCount(0)
}

for (const host of hosts) {
  test.describe(`from ${host}`, () => {
    test("the home page Sign in button signs the Member in and the header shows it", async ({ page, request }) => {
      const member = await newMember(request)

      await page.goto(`${host}/`)
      await page.getByRole("banner").getByRole("button", { name: "Sign in" }).click()
      await keycloakLogin(page, member)

      await expect(page).toHaveURL(`${host}/`)
      await expectSignedInHeader(page)

      // The session is real: a protected page renders instead of bouncing to sign-in.
      await page.getByRole("banner").getByRole("link", { name: "Account" }).click()
      await expect(page).toHaveURL(`${host}/account`)
      await expect(page.getByTestId("member-tier")).toContainText("Free Tier")
    })

    test("opening a protected page signs in and returns there", async ({ page, request }) => {
      const member = await newMember(request)

      // Straight to Keycloak: no intermediate "Sign in with Keycloak" page.
      await page.goto(`${host}/studio`)
      await keycloakLogin(page, member)

      await expect(page).toHaveURL(`${host}/studio`)
      await expect(page.getByRole("heading", { name: "Studio" })).toBeVisible()
      await expectSignedInHeader(page)
    })

    test("the logo and Explore lead home; Feed leads to the dashboard", async ({ page, request }) => {
      const member = await newMember(request)
      await page.goto(`${host}/studio`)
      await keycloakLogin(page, member)
      await expect(page).toHaveURL(`${host}/studio`)
      const banner = page.getByRole("banner")

      await banner.getByRole("link", { name: "TALOVYN" }).click()
      await expect(page).toHaveURL(`${host}/`)
      await banner.getByRole("link", { name: "Feed" }).click()
      await expect(page).toHaveURL(`${host}/dashboard`)
      await banner.getByRole("link", { name: "Explore" }).click()
      await expect(page).toHaveURL(`${host}/`)
      await expectSignedInHeader(page)
    })

    test("My Gallery opens the signed-in Member's own gallery", async ({ page, request }) => {
      const member = await newMember(request)
      await page.goto(`${host}/studio`)
      await keycloakLogin(page, member)
      await expect(page).toHaveURL(`${host}/studio`)

      await page.getByRole("banner").getByRole("link", { name: "My Gallery" }).click()

      await expect(page.getByRole("heading", { name: `${member.alias}’s Gallery` })).toBeVisible()
    })

    test("the signed-in header persists on public pages", async ({ page, request }) => {
      const member = await newMember(request)
      // Straight to Keycloak: no intermediate "Sign in with Keycloak" page.
      await page.goto(`${host}/studio`)
      await keycloakLogin(page, member)
      await expect(page).toHaveURL(`${host}/studio`)

      for (const path of ["/", "/dashboard"]) {
        await page.goto(`${host}${path}`)
        await expectSignedInHeader(page)
      }
    })
  })
}
