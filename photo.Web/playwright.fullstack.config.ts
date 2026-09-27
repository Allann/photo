import { defineConfig, devices } from "@playwright/test"

/**
 * Full-stack browser checks against a running AppHost (Keycloak, API, database, storage).
 * Start the AppHost first, then: npm run test:e2e:fullstack
 */
export default defineConfig({
  testDir: "./e2e/fullstack",
  reporter: "list",
  timeout: 60_000,
  use: {
    ...devices["Desktop Chrome"],
    // Keycloak serves the Aspire dev certificate.
    ignoreHTTPSErrors: true,
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
})
