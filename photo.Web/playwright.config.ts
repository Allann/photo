import { defineConfig, devices } from "@playwright/test"

const PORT = 3100
const CI = !!process.env.CI

/**
 * Browser regression tests (see docs/ui-regression-testing.md).
 * Runs a production build with `next start`, so it never clashes with the Aspire `next dev` server.
 * Public specs stub the /backend, /img and /api/auth boundaries in the browser: no API or Keycloak needed.
 */
export default defineConfig({
  testDir: "./e2e",
  // Full-stack specs need a running AppHost; they have their own config (playwright.fullstack.config.ts).
  testIgnore: "fullstack/**",
  fullyParallel: true,
  forbidOnly: CI,
  retries: CI ? 2 : 0,
  reporter: CI ? [["html", { open: "never" }], ["list"]] : "list",
  snapshotPathTemplate: "{testDir}/__screenshots__/{testFilePath}/{arg}-{projectName}-{platform}{ext}",
  expect: {
    toHaveScreenshot: { animations: "disabled", caret: "hide" },
  },
  use: {
    baseURL: `http://localhost:${PORT}`,
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
    video: CI ? "retain-on-failure" : "off",
  },
  projects: [
    { name: "desktop-chromium", use: { ...devices["Desktop Chrome"], viewport: { width: 1440, height: 900 } } },
    { name: "mobile-chromium", use: { ...devices["Pixel 7"], viewport: { width: 390, height: 844 } } },
  ],
  webServer: {
    command: `npm run build && npx next start -p ${PORT}`,
    url: `http://localhost:${PORT}`,
    reuseExistingServer: !CI,
    timeout: 180_000,
    env: {
      // Browser calls to the API are stubbed; the server-side target only needs to be a valid URL.
      API_URL: "http://127.0.0.1:9",
      AUTH_SECRET: "e2e-only-secret-not-used-for-real-sessions",
      AUTH_TRUST_HOST: "true",
      AUTH_KEYCLOAK_ID: "photo-web",
      AUTH_KEYCLOAK_SECRET: "unused",
      AUTH_KEYCLOAK_ISSUER: "http://127.0.0.1:9/realms/photo",
    },
  },
})
