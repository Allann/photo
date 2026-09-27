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
npm test
```
