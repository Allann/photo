# UI Regression Testing

## Decision

Use **Playwright Test** as the browser-test runner for `photo.Web`. It should own both behavioural browser checks and a deliberately small set of screenshot assertions. Keep Vitest and Testing Library for component behaviour; browser tests cover routing, browser rendering, responsive layout, auth boundaries, and the web/API seam.

Do not begin with a visual test for every route. This application has image grids, live API data, authentication, and responsive masonry-style columns. Large, full-page pixel suites would be slow and noisy. Instead, maintain a small set of stable, representative visual contracts and a broader set of semantic browser assertions.

## Current project findings

- `photo.Web` is a Next.js 16 App Router application using Tailwind CSS v4, TanStack Query, and NextAuth/Keycloak.
- Vitest and Testing Library already test the upload form, taxonomy tree, and query hooks. MSW is already installed, but there is no browser runner or browser-test CI job.
- The GitHub workflow currently builds and tests only the .NET solution; it does not install the web dependencies or run `photo.Web` tests.
- Public flows that are ready for deterministic browser coverage are the taxonomy browser (`/`), public group pages (`/groups/:id`), and public member galleries (`/gallery/:memberId`).
- Protected Studio, dashboard, and account flows need a test login state. The existing API test fixtures already show how to create members and get Keycloak access tokens, but NextAuth also needs its browser session cookie.

## Target test layers

| Layer | Tool | Purpose | Frequency |
|---|---|---|---|
| Component and hook tests | Vitest + Testing Library + MSW | Validation, error states, and isolated interaction | Every PR |
| Browser functional tests | Playwright | Routing, interactions, request/response boundaries, responsive behaviour, and auth boundaries | Every PR |
| Visual contracts | Playwright `toHaveScreenshot` | Detect meaningful layout, styling, and rendering regressions | Every PR on Chromium; scheduled/cross-browser as capacity allows |
| Full-stack smoke tests | Playwright against the real test stack | Prove Keycloak, NextAuth, API, database, storage, and upload work together | Every PR for a small smoke set; before release for the complete set |

## Repository layout to add

```text
photo.Web/
  playwright.config.ts
  e2e/
    fixtures/
      public-api.ts          # deterministic /backend route stubs for visual contracts
      authenticated-page.ts  # storage state and authenticated helpers
    support/
      seed.ts                # calls test-only fixture mechanism; no production endpoint
      selectors.ts           # shared semantic locator helpers, only when genuinely reused
    visual/
      taxonomy.spec.ts
      public-gallery.spec.ts
      group.spec.ts
    journeys/
      studio-share.spec.ts
      group-membership.spec.ts
      gallery-lightbox.spec.ts
  test-results/              # gitignored
  playwright-report/         # gitignored
```

Add `@playwright/test` to `devDependencies`, scripts named `test:e2e`, `test:e2e:ui`, and `test:e2e:update`, and ignore Playwright output. Do not add a second assertion library or use Cypress alongside Playwright.

## Deterministic test data

### Visual contracts: stub only the web boundary

For public visual tests, use `page.route("**/backend/**", ...)` or an MSW-compatible browser fixture to return fixed taxonomy, group, gallery, and image metadata. Use local fixture images committed under `photo.Web/e2e/fixtures/images/`, with known dimensions. Fix dates, aliases, counts, and viewport size.

This makes screenshot failures about the UI rather than database order, network timing, EXIF extraction, watermark rendering, or images fetched from external storage. It also lets these tests run using `next dev` or `next start` without Keycloak.

### Full-stack journeys: seed through a test-only harness

Do not make browser tests share a developer database, mutate a shared test account, scrape Keycloak screens, or add an unauthenticated production API endpoint for seeding.

Create an environment-gated test harness that is available only when `E2E_TEST_MODE=true`. It should:

1. Reset or isolate the database for each worker/run.
2. Create named deterministic members, groups, Works, Posts, and image blobs.
3. Return test credentials or establish a browser session.
4. Be unreachable when test mode is absent, including deployed environments.

The implementation may live in a dedicated `photo.E2E` host or an API integration-test support project; keep it out of normal production routes. Prefer one test database/schema per Playwright worker to reduce serialisation and cleanup problems.

For authenticated web tests, use Playwright `storageState` created once per role. The helper must complete the supported Keycloak/NextAuth sign-in flow or create the exact NextAuth session expected by the app; an API bearer token alone is insufficient because server-rendered Studio and Account pages call `auth()`.

Use at least these roles:

- Guest — public owner-approved content only.
- Member — private Studio, group membership, and logged-in image tier.
- Group Admin — moderation/admin affordances when those flows exist.
- Paid Member — tier-limited experiences when they arrive.

## Visual contract rules

Take screenshots of stable regions, not every full document. Name them by user-visible state and browser project, for example `taxonomy--collapsed-chromium-linux.png`.

Initial visual contracts:

1. Taxonomy browser: loaded tree, selected node, and group cards.
2. Public group: guest header, group metadata, and a populated photo grid.
3. Public member gallery: populated grid and the open photo/lightbox state.
4. Studio: empty state and populated Work card (authenticated, fixture-backed).
5. Share Work form: normal and invalid-file validation states.

Set the viewport explicitly: desktop `1440x900` and mobile `390x844`. Mask or avoid dynamic pixels (remote image decode artefacts, timestamps, random IDs, animation, and loading skeletons). Disable CSS animations in the Playwright test setup, wait for the intended semantic state, then take the screenshot. Do not use arbitrary `waitForTimeout` calls.

Use screenshot thresholds sparingly. Start at zero for deterministic fixtures. If anti-aliasing differs between runners, use a small documented threshold or a Playwright snapshot project pinned to Linux Chromium; do not raise thresholds merely to silence a failure.

Review changed baseline images in pull requests exactly as code changes. Updating snapshots is an explicit command and must never happen in the normal CI command.

## Locator and accessibility rules

Prefer `getByRole`, `getByLabel`, and `getByText` when the visible UI has a stable accessible name. This matches the current Testing Library style. Add `data-testid` only where a stable semantic locator does not exist, such as a repeated photo card or a non-text visual region.

As implementation work touches the following controls, make their accessible intent unambiguous:

- Taxonomy expansion needs a unique accessible name plus `aria-expanded`; `aria-label="expand"` is too generic for a tree with several nodes.
- The photo-card image area is currently a clickable `div`; use a semantic button or equivalent keyboard behaviour before writing an interaction test for it.
- The custom upload drop zone should support keyboard activation and drag/drop if that is a supported product promise; otherwise test the labelled file input directly.

Do not write tests based on Tailwind classes, DOM hierarchy, list indices, generated IDs, or hard-coded sleep durations.

## First implementation backlog for an AI agent

1. Read `photo.Web/AGENTS.md` and the current Next.js 16 documentation in `photo.Web/node_modules/next/dist/docs/` before changing configuration.
2. Add Playwright, `playwright.config.ts`, scripts, and ignored output directories. Configure a local `webServer` and Chromium as the required PR project. Make retries, trace, screenshot, and video conditional on failure in CI.
3. Add one public visual spec for taxonomy with intercepted `/backend/taxonomy/` and `/backend/groups?...` responses. Assert the selected group state semantically and snapshot the stable content region at both required viewports.
4. Add a public gallery functional spec with deterministic image fixtures. Verify guest-visible content and that opening a photo displays its EXIF and shooting context. Snapshot only the gallery/lightbox regions.
5. Define and implement the test-only full-stack fixture contract before adding any protected journey. Document how it creates a valid NextAuth browser session for each role.
6. Add the Studio share smoke journey: signed-in member opens `/studio/share`, uploads the committed small JPEG, adds shooting context, submits, and observes the new Work in Studio. Verify the API-side record through the test harness rather than timing the UI.
7. Add a `web-tests` GitHub Actions job. It must install from `photo.Web/package-lock.json`, run lint, Vitest, install the pinned Chromium browser, and run the required Playwright project. Upload Playwright reports, traces, and actual/diff screenshots on failure. Keep baseline update rights out of CI.
8. Add the remaining critical journeys incrementally as features arrive: join/leave group, guest vs member image tier, exhibit/unexhibit, post Work to group, appreciation, critique, and account tier display.

## Definition of done for each browser test

- It describes a user-visible outcome and uses deterministic data.
- It waits on a meaningful UI or request state, never a fixed delay.
- It uses accessible locators or a narrowly justified test id.
- It cleans up through the isolated test fixture, not production data.
- Failure retains a trace, screenshot, and report artifact in CI.
- A screenshot assertion is included only when a visual regression would be meaningful; functional tests do not need snapshots by default.

## Commands after implementation

```bash
cd photo.Web
npm run lint
npm test
npm run test:e2e
npm run test:e2e:update # intentional baseline update only
```

Run the lint and full test suite before committing. When refactoring components for testability, preserve existing directives such as ESLint disable comments.
