import { test, expect } from "@playwright/test"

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

for (const host of hosts) {
  test(`a Member signs in through Keycloak starting from ${host}`, async ({ page, request }) => {
    const id = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`
    const email = `e2e-${id}@example.com`
    const password = "P@ssword1!"

    // Keycloak self-registration is off; Members are created through the API (via the web's /backend rewrite).
    // Node cannot resolve *.localhost names (Chromium can), so registration always goes via localhost.
    const registered = await request.post(`${registerVia}/backend/auth/register`, {
      data: { email, alias: `E2E${id}`, password },
    })
    expect(registered.status(), await registered.text()).toBe(201)

    await page.goto(`${host}/studio`)
    await page.getByRole("button", { name: /keycloak/i }).click()
    await page.locator("#username").fill(email)
    await page.locator("#password").fill(password)
    await page.locator("#kc-login").click()

    await expect(page).toHaveURL(`${host}/studio`)
    await expect(page.getByRole("heading", { name: "Studio" })).toBeVisible()
    await expect(page.getByText("Server error")).toHaveCount(0)

    await page.goto(`${host}/account`)
    await expect(page.getByTestId("member-tier")).toContainText("Free Tier")
  })
}
