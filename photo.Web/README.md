# photo.Web

Next.js 16 frontend for Talovyn Community.

## Running locally

**Preferred:** Start everything via the Aspire AppHost from the solution root:

```bash
dotnet run --project photo.AppHost
```

This starts the API, Keycloak, PostgreSQL, Azurite, and this Next.js app together. The Aspire dashboard shows live logs and endpoint URLs.

**Standalone (without Aspire):**

1. Copy `.env.local.example` to `.env.local` and fill in the values
2. `npm install`
3. `npm run dev`

The app is available at `http://localhost:3000`.

## Auth secrets

`AUTH_SECRET` and `AUTH_KEYCLOAK_SECRET` are not injected by Aspire and must be set manually in `.env.local`. See `.env.local.example` for all required variables.

The Keycloak `photo` realm — including the `photo-web` client and its dev secret — is seeded automatically on startup from `photo.AppHost/Realms/photo-realm.json`, so no manual realm setup is needed. `AUTH_KEYCLOAK_SECRET` must match the `photo-web` client secret in that file.

## How the web reaches the API

- **Browser → API** goes through the same-origin `/backend/*` rewrite in `next.config.ts` (target: `API_URL`), so the API needs no CORS policy.
- **Server Components and Server Actions** call `API_URL` directly with the signed-in Member's token (`lib/api/server.ts`, `lib/actions/`).
- **Images** load from `/img/{blobId}`, a route handler that forwards the Member's token to the API's `GET /images/{blobId}`. The API chooses what a caller may see (guests: Thumbnails of Owner Approved Posts or Exhibited Works only).
- **Accounts** are created through the API (`POST /auth/register`, e.g. from Scalar); Keycloak self-registration is disabled. Sign in via `/api/auth/signin`. The Site Admin grants the Paid Tier with `PUT /admin/members/{id}/paid-tier`.

## Main pages

| Route | What it is |
|---|---|
| `/` | Taxonomy browser and Groups |
| `/groups/{id}` | Group feed; join / leave |
| `/studio` | Private Studio: your Works, Exhibit toggle and Free Tier counter, gallery order, Post to a Group |
| `/studio/share` | Share a JPG as a new Work, optionally Posting it straight away |
| `/post/{id}` | A Post with its Version's EXIF and the Work's Shooting Context |
| `/gallery/{memberId}` | Public Member Gallery of Exhibited Works |
| `/account` | Your tier |

## Tech stack

| Concern | Choice |
|---|---|
| Framework | Next.js 16 (TypeScript), App Router |
| Styling | Tailwind CSS v4 + shadcn/ui (zinc dark theme, amber accent) |
| Data fetching | TanStack Query v5 |
| Auth | NextAuth v5 — Keycloak OIDC |
| Tests | Vitest + @testing-library/react |

## Running tests

```bash
npm test                  # Vitest: components and hooks
npm run test:e2e          # Playwright: browser journeys + visual contracts (builds, then `next start` on :3100)
npm run test:e2e:ui       # Playwright UI mode
npm run test:e2e:update   # intentionally regenerate screenshot baselines, then review them in the PR
npm run test:e2e:fullstack  # real Keycloak sign-in from localhost:3000 and web-photo.dev.localhost:3000 (AppHost must be running)
```

Browser tests follow [docs/ui-regression-testing.md](../docs/ui-regression-testing.md). The public specs in `e2e/` stub
the `/backend`, `/img` and `/api/auth/session` boundaries with fixed data (`e2e/fixtures/`), so they need no API,
database or Keycloak, and they run alongside an Aspire `next dev` server without clashing. Screenshot tests are tagged
`@visual`; baselines are per platform, and CI skips `@visual` until Linux baselines are committed. The stubbed suite
cannot catch sign-in problems, so `e2e/fullstack/` signs in for real against a running AppHost, from every host the web
is reached on (override with `E2E_WEB_HOSTS`). Other protected journeys (sharing, posting, exhibiting) still need the
test-only harness described in that doc.
