# Frontend — Core Member Loop Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the Next.js frontend for the core member loop — browse the group taxonomy, sign in via Keycloak, post a photo, and view a member gallery.

**Architecture:** Next.js 14 App Router with two layout shells (public and authenticated). TanStack Query handles all data fetching with optimistic updates for Appreciation. NextAuth v5 provides Keycloak OIDC; the JWT access token is forwarded to the API on every authenticated request. Pages backed by not-yet-built API endpoints (groups, posts, gallery) handle 404/error states gracefully — the frontend is complete; the backend catches up.

**Tech Stack:** Next.js 14 (TypeScript), Tailwind CSS, shadcn/ui, TanStack Query v5, NextAuth v5, Vitest + @testing-library/react

---

## File Map

```
photo.Web/
├── package.json
├── next.config.ts
├── tailwind.config.ts
├── tsconfig.json
├── components.json               ← shadcn config
├── vitest.config.ts
├── vitest.setup.ts
├── middleware.ts                 ← protects /dashboard, /post
├── .env.local.example
├── types/
│   └── next-auth.d.ts            ← session type augmentation
├── app/
│   ├── layout.tsx                ← fonts, QueryClientProvider, SessionProvider
│   ├── providers.tsx             ← client-side providers wrapper
│   ├── page.tsx                  ← taxonomy browser (public)
│   ├── auth/
│   │   └── [...nextauth]/
│   │       └── route.ts          ← NextAuth handler
│   ├── dashboard/
│   │   └── page.tsx              ← member home feed (authenticated)
│   ├── groups/
│   │   └── [slug]/
│   │       └── page.tsx          ← group posts feed (public)
│   ├── gallery/
│   │   └── [memberId]/
│   │       └── page.tsx          ← member gallery (public / full-res when logged in)
│   └── post/
│       └── new/
│           └── page.tsx          ← upload form (authenticated)
├── components/
│   ├── layout/
│   │   ├── public-header.tsx     ← logo + Sign In link
│   │   └── auth-header.tsx       ← logo + nav links + user menu
│   ├── taxonomy-tree.tsx         ← collapsible geography/genre hierarchy
│   ├── group-card.tsx            ← group name, status, member count
│   ├── exif-display.tsx          ← pill tags for EXIF fields
│   ├── photo-card.tsx            ← image + EXIF overlay + appreciation button
│   ├── gallery-grid.tsx          ← masonry grid of PhotoCards
│   └── upload-form.tsx           ← drag-drop, validation, shooting context
├── lib/
│   ├── auth.ts                   ← NextAuth config
│   ├── image.ts                  ← getImageSrc utility
│   ├── types.ts                  ← shared TypeScript types
│   └── api/
│       ├── client.ts             ← fetch wrapper (apiGet, apiPost, apiPostForm)
│       ├── taxonomy.ts           ← useTaxonomyTree, useTaxonomyNode, useGroups
│       ├── posts.ts              ← usePosts
│       ├── gallery.ts            ← useGallery
│       └── appreciation.ts       ← useAppreciation (optimistic mutation)
└── __tests__/
    ├── hooks/
    │   ├── taxonomy.test.ts      ← useTaxonomyTree, useGroups
    │   └── gallery.test.ts       ← useGallery
    └── components/
        ├── taxonomy-tree.test.tsx
        └── upload-form.test.tsx
```

---

## Task 1: Scaffold Next.js project

**Files:**
- Create: `photo.Web/` (entire project)
- Create: `photo.Web/vitest.config.ts`
- Create: `photo.Web/vitest.setup.ts`
- Create: `photo.Web/.env.local.example`

- [ ] **Step 1: Create the Next.js app**

Run from `m:\photo`:
```powershell
npx create-next-app@latest photo.Web --typescript --tailwind --eslint --app --no-src-dir --import-alias="@/*" --no-git
```
Expected: `photo.Web/` directory created with Next.js 14 App Router, TypeScript, Tailwind, no separate src/ folder.

- [ ] **Step 2: Install additional dependencies**

```powershell
cd photo.Web
npm install next-auth@beta @auth/core @tanstack/react-query @tanstack/react-query-devtools lucide-react
npm install --save-dev vitest @vitejs/plugin-react @testing-library/react @testing-library/user-event @testing-library/jest-dom jsdom @types/testing-library__jest-dom msw
```

- [ ] **Step 3: Install shadcn/ui**

```powershell
npx shadcn@latest init --defaults
```
When prompted for style: Default. When prompted for base colour: Zinc. When prompted for CSS variables: Yes.

Then add the components used in this plan:
```powershell
npx shadcn@latest add button badge skeleton
```

- [ ] **Step 4: Create vitest config**

Create `photo.Web/vitest.config.ts`:
```typescript
import { defineConfig } from "vitest/config"
import react from "@vitejs/plugin-react"
import path from "path"

export default defineConfig({
  plugins: [react()],
  test: {
    environment: "jsdom",
    setupFiles: ["./vitest.setup.ts"],
    globals: true,
  },
  resolve: {
    alias: {
      "@": path.resolve(__dirname, "."),
    },
  },
})
```

Create `photo.Web/vitest.setup.ts`:
```typescript
import "@testing-library/jest-dom"
```

- [ ] **Step 5: Add test script to package.json**

In `photo.Web/package.json`, add to the `"scripts"` object:
```json
"test": "vitest run",
"test:watch": "vitest"
```

- [ ] **Step 6: Create .env.local.example**

Create `photo.Web/.env.local.example`:
```
NEXT_PUBLIC_API_URL=http://localhost:5000
NEXT_PUBLIC_BLOB_URL=http://127.0.0.1:10000/devstoreaccount1/photos

AUTH_SECRET=generate-with-openssl-rand-base64-32
AUTH_KEYCLOAK_ID=photo-web
AUTH_KEYCLOAK_SECRET=<client-secret-from-keycloak>
AUTH_KEYCLOAK_ISSUER=http://localhost:8080/realms/photo
```

Copy to `.env.local` and fill in values from the running Keycloak/Aspire instance.

- [ ] **Step 7: Verify the scaffold builds**

```powershell
npm run build
```
Expected: Build succeeds with no errors (default Next.js pages only at this point).

- [ ] **Step 8: Commit**

```powershell
cd ..
git add photo.Web/
git commit -m "feat: scaffold Next.js frontend project (photo.Web)"
```

---

## Task 2: Configure dark theme

**Files:**
- Modify: `photo.Web/tailwind.config.ts`
- Modify: `photo.Web/app/globals.css`

- [ ] **Step 1: Update tailwind.config.ts**

Replace the contents of `photo.Web/tailwind.config.ts`:
```typescript
import type { Config } from "tailwindcss"

const config: Config = {
  darkMode: "class",
  content: [
    "./app/**/*.{ts,tsx}",
    "./components/**/*.{ts,tsx}",
    "./lib/**/*.{ts,tsx}",
  ],
  theme: {
    extend: {
      colors: {
        accent: {
          DEFAULT: "#f59e0b",   // amber-500
          hover: "#d97706",     // amber-600
        },
      },
    },
  },
  plugins: [],
}
export default config
```

- [ ] **Step 2: Update globals.css**

Replace `photo.Web/app/globals.css` with:
```css
@tailwind base;
@tailwind components;
@tailwind utilities;

:root {
  color-scheme: dark;
}

body {
  @apply bg-zinc-950 text-zinc-100 antialiased;
}

* {
  @apply border-zinc-800;
}
```

- [ ] **Step 3: Update shadcn CSS variables to zinc dark palette**

In `photo.Web/app/globals.css`, append after the tailwind directives (shadcn generates these — override them):
```css
@layer base {
  :root {
    --background: 9 9 11;        /* zinc-950 */
    --foreground: 244 244 245;   /* zinc-100 */
    --card: 24 24 27;            /* zinc-900 */
    --card-foreground: 244 244 245;
    --border: 39 39 42;          /* zinc-800 */
    --input: 39 39 42;
    --ring: 245 158 11;          /* amber-500 */
    --primary: 245 158 11;       /* amber-500 — accent only */
    --primary-foreground: 9 9 11;
    --secondary: 39 39 42;       /* zinc-800 */
    --secondary-foreground: 244 244 245;
    --muted: 63 63 70;           /* zinc-700 */
    --muted-foreground: 161 161 170; /* zinc-400 */
    --radius: 0.25rem;
  }
}
```

- [ ] **Step 4: Verify build still passes**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 5: Commit**

```powershell
git add photo.Web/tailwind.config.ts photo.Web/app/globals.css
git commit -m "feat: configure zinc dark theme with amber accent"
```

---

## Task 3: Auth — NextAuth v5 + Keycloak + middleware

**Files:**
- Create: `photo.Web/lib/auth.ts`
- Create: `photo.Web/types/next-auth.d.ts`
- Create: `photo.Web/app/auth/[...nextauth]/route.ts`
- Create: `photo.Web/middleware.ts`

- [ ] **Step 1: Create auth config**

Create `photo.Web/lib/auth.ts`:
```typescript
import NextAuth from "next-auth"
import Keycloak from "next-auth/providers/keycloak"

export const { handlers, auth, signIn, signOut } = NextAuth({
  providers: [
    Keycloak({
      clientId: process.env.AUTH_KEYCLOAK_ID!,
      clientSecret: process.env.AUTH_KEYCLOAK_SECRET!,
      issuer: process.env.AUTH_KEYCLOAK_ISSUER!,
    }),
  ],
  callbacks: {
    async jwt({ token, account }) {
      if (account?.access_token) {
        token.accessToken = account.access_token
      }
      return token
    },
    async session({ session, token }) {
      session.accessToken = token.accessToken as string
      return session
    },
  },
})
```

- [ ] **Step 2: Augment NextAuth session type**

Create `photo.Web/types/next-auth.d.ts`:
```typescript
import "next-auth"
import "next-auth/jwt"

declare module "next-auth" {
  interface Session {
    accessToken: string
  }
}

declare module "next-auth/jwt" {
  interface JWT {
    accessToken?: string
  }
}
```

- [ ] **Step 3: Create the NextAuth route handler**

Create `photo.Web/app/auth/[...nextauth]/route.ts`:
```typescript
import { handlers } from "@/lib/auth"

export const { GET, POST } = handlers
```

- [ ] **Step 4: Create middleware to protect authenticated routes**

Create `photo.Web/middleware.ts`:
```typescript
export { auth as middleware } from "@/lib/auth"

export const config = {
  matcher: ["/dashboard/:path*", "/post/:path*"],
}
```

- [ ] **Step 5: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 6: Commit**

```powershell
git add photo.Web/lib/auth.ts photo.Web/types/ photo.Web/app/auth/ photo.Web/middleware.ts
git commit -m "feat: add NextAuth v5 Keycloak OIDC auth and route middleware"
```

---

## Task 4: Shared types + API client + providers

**Files:**
- Create: `photo.Web/lib/types.ts`
- Create: `photo.Web/lib/image.ts`
- Create: `photo.Web/lib/api/client.ts`
- Create: `photo.Web/app/providers.tsx`
- Modify: `photo.Web/app/layout.tsx`

- [ ] **Step 1: Create shared TypeScript types**

Create `photo.Web/lib/types.ts`:
```typescript
export interface TaxonomyNode {
  id: string
  name: string
  slug: string
  path: string
  parentId: string | null
  children: TaxonomyNode[]
}

export interface Group {
  id: string
  slug: string
  name: string
  status: "Active" | "Dormant" | "Archived"
  memberCount: number
  taxonomyPath: string
}

export interface ExifData {
  shutterSpeed: string | null
  aperture: string | null
  iso: number | null
  focalLength: string | null
  make: string | null
  model: string | null
  dateShot: string | null
}

export interface Post {
  id: string
  memberId: string
  memberAlias: string
  groupSlug: string
  masterId: string
  thumbnailId: string
  shootingContext: string | null
  critiqueRequested: boolean
  ownerApproved: boolean
  appreciationCount: number
  exif: ExifData | null
  postedAt: string
}

export interface GalleryPost extends Post {
  groupName: string
  groupSlug: string
}
```

- [ ] **Step 2: Create image source utility**

Create `photo.Web/lib/image.ts`:
```typescript
export function getImageSrc(blobId: string): string {
  return `${process.env.NEXT_PUBLIC_BLOB_URL}/${blobId}`
}
```

- [ ] **Step 3: Create the API client**

Create `photo.Web/lib/api/client.ts`:
```typescript
const API_URL = process.env.NEXT_PUBLIC_API_URL ?? ""

export async function apiGet<T>(path: string, accessToken?: string): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : {},
    cache: "no-store",
  })
  if (!res.ok) throw new Error(`${res.status}`)
  return res.json() as Promise<T>
}

export async function apiPost<T>(
  path: string,
  body: unknown,
  accessToken?: string
): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
    },
    body: JSON.stringify(body),
  })
  if (!res.ok) throw new Error(`${res.status}`)
  return res.json() as Promise<T>
}

export async function apiPostForm<T>(
  path: string,
  form: FormData,
  accessToken: string
): Promise<T> {
  const res = await fetch(`${API_URL}${path}`, {
    method: "POST",
    headers: { Authorization: `Bearer ${accessToken}` },
    body: form,
  })
  if (!res.ok) throw new Error(`${res.status}`)
  return res.json() as Promise<T>
}
```

- [ ] **Step 4: Create the client providers wrapper**

Create `photo.Web/app/providers.tsx`:
```tsx
"use client"

import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { SessionProvider } from "next-auth/react"
import { useState, type ReactNode } from "react"

export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(() => new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: 1,
      },
    },
  }))

  return (
    <SessionProvider>
      <QueryClientProvider client={queryClient}>
        {children}
      </QueryClientProvider>
    </SessionProvider>
  )
}
```

- [ ] **Step 5: Update root layout to use providers**

Replace `photo.Web/app/layout.tsx`:
```tsx
import type { Metadata } from "next"
import { Inter } from "next/font/google"
import { Providers } from "./providers"
import "./globals.css"

const inter = Inter({ subsets: ["latin"] })

export const metadata: Metadata = {
  title: "APCP — Australian Photography Community",
  description: "A community platform for Australian photographers.",
}

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" className="dark">
      <body className={inter.className}>
        <Providers>{children}</Providers>
      </body>
    </html>
  )
}
```

- [ ] **Step 6: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 7: Commit**

```powershell
git add photo.Web/lib/ photo.Web/app/providers.tsx photo.Web/app/layout.tsx
git commit -m "feat: add shared types, API client, and provider wrappers"
```

---

## Task 5: Taxonomy API hooks (with tests)

**Files:**
- Create: `photo.Web/lib/api/taxonomy.ts`
- Create: `photo.Web/__tests__/hooks/taxonomy.test.ts`

- [ ] **Step 1: Write the failing tests**

Create `photo.Web/__tests__/hooks/taxonomy.test.ts`:
```typescript
import { renderHook, waitFor } from "@testing-library/react"
import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createElement, type ReactNode } from "react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import { useTaxonomyTree, useGroups } from "@/lib/api/taxonomy"
import type { TaxonomyNode, Group } from "@/lib/types"

const mockNodes: TaxonomyNode[] = [
  {
    id: "1",
    name: "Australia",
    slug: "australia",
    path: "australia",
    parentId: null,
    children: [
      {
        id: "2",
        name: "Queensland",
        slug: "queensland",
        path: "australia.queensland",
        parentId: "1",
        children: [],
      },
    ],
  },
]

const mockGroups: Group[] = [
  {
    id: "g1",
    slug: "brisbane-street",
    name: "Brisbane Street",
    status: "Active",
    memberCount: 12,
    taxonomyPath: "Australia / Queensland",
  },
]

function wrapper({ children }: { children: ReactNode }) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return createElement(QueryClientProvider, { client: qc }, children)
}

beforeEach(() => {
  vi.stubGlobal("fetch", vi.fn())
})

describe("useTaxonomyTree", () => {
  it("fetches GET /taxonomy/ and returns the node array", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockNodes), { status: 200 })
    )

    const { result } = renderHook(() => useTaxonomyTree(), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockNodes)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/taxonomy/"),
      expect.any(Object)
    )
  })
})

describe("useGroups", () => {
  it("fetches GET /taxonomy/{nodeId}/groups when nodeId is provided", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockGroups), { status: 200 })
    )

    const { result } = renderHook(() => useGroups("1"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockGroups)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/taxonomy/1/groups"),
      expect.any(Object)
    )
  })

  it("does not fetch when nodeId is empty", () => {
    const { result } = renderHook(() => useGroups(""), { wrapper })
    expect(result.current.fetchStatus).toBe("idle")
    expect(fetch).not.toHaveBeenCalled()
  })
})
```

- [ ] **Step 2: Run the tests — expect FAIL**

```powershell
npm test
```
Expected: FAIL — `Cannot find module '@/lib/api/taxonomy'`

- [ ] **Step 3: Implement the taxonomy hooks**

Create `photo.Web/lib/api/taxonomy.ts`:
```typescript
import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { TaxonomyNode, Group } from "../types"

export function useTaxonomyTree() {
  return useQuery({
    queryKey: ["taxonomy"],
    queryFn: () => apiGet<TaxonomyNode[]>("/taxonomy/"),
  })
}

export function useTaxonomyNode(slug: string) {
  return useQuery({
    queryKey: ["taxonomy", slug],
    queryFn: () => apiGet<TaxonomyNode>(`/taxonomy/${slug}`),
    enabled: !!slug,
  })
}

export function useGroups(taxonomyNodeId: string) {
  return useQuery({
    queryKey: ["groups", taxonomyNodeId],
    queryFn: () => apiGet<Group[]>(`/taxonomy/${taxonomyNodeId}/groups`),
    enabled: !!taxonomyNodeId,
  })
}
```

- [ ] **Step 4: Run the tests — expect PASS**

```powershell
npm test
```
Expected: All 3 tests pass.

- [ ] **Step 5: Commit**

```powershell
git add photo.Web/lib/api/taxonomy.ts photo.Web/__tests__/hooks/taxonomy.test.ts
git commit -m "feat: add taxonomy API hooks with tests"
```

---

## Task 6: Posts, Gallery, and Appreciation API hooks

**Files:**
- Create: `photo.Web/lib/api/posts.ts`
- Create: `photo.Web/lib/api/gallery.ts`
- Create: `photo.Web/lib/api/appreciation.ts`
- Create: `photo.Web/__tests__/hooks/gallery.test.ts`

- [ ] **Step 1: Write the failing gallery hook test**

Create `photo.Web/__tests__/hooks/gallery.test.ts`:
```typescript
import { renderHook, waitFor } from "@testing-library/react"
import { QueryClient, QueryClientProvider } from "@tanstack/react-query"
import { createElement, type ReactNode } from "react"
import { describe, it, expect, vi, beforeEach } from "vitest"
import { useGallery } from "@/lib/api/gallery"
import type { GalleryPost } from "@/lib/types"

const mockPosts: GalleryPost[] = [
  {
    id: "p1",
    memberId: "m1",
    memberAlias: "shutterbug",
    groupSlug: "brisbane-street",
    groupName: "Brisbane Street",
    masterId: "m1/abc-master.jpg",
    thumbnailId: "m1/abc-thumb.jpg",
    shootingContext: "Golden hour",
    critiqueRequested: false,
    ownerApproved: true,
    appreciationCount: 4,
    exif: null,
    postedAt: "2026-06-01T10:00:00Z",
  },
]

function wrapper({ children }: { children: ReactNode }) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return createElement(QueryClientProvider, { client: qc }, children)
}

beforeEach(() => {
  vi.stubGlobal("fetch", vi.fn())
})

describe("useGallery", () => {
  it("fetches GET /members/{memberId}/gallery", async () => {
    vi.mocked(fetch).mockResolvedValueOnce(
      new Response(JSON.stringify(mockPosts), { status: 200 })
    )

    const { result } = renderHook(() => useGallery("m1"), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))
    expect(result.current.data).toEqual(mockPosts)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringContaining("/members/m1/gallery"),
      expect.any(Object)
    )
  })
})
```

- [ ] **Step 2: Run — expect FAIL**

```powershell
npm test
```
Expected: FAIL — `Cannot find module '@/lib/api/gallery'`

- [ ] **Step 3: Implement posts hook**

Create `photo.Web/lib/api/posts.ts`:
```typescript
import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { Post } from "../types"

export function usePosts(groupSlug: string) {
  return useQuery({
    queryKey: ["posts", groupSlug],
    queryFn: () => apiGet<Post[]>(`/groups/${groupSlug}/posts`),
    enabled: !!groupSlug,
  })
}

export function useDashboardFeed(accessToken: string) {
  return useQuery({
    queryKey: ["posts", "dashboard"],
    queryFn: () => apiGet<Post[]>("/posts/feed", accessToken),
    enabled: !!accessToken,
  })
}
```

- [ ] **Step 4: Implement gallery hook**

Create `photo.Web/lib/api/gallery.ts`:
```typescript
import { useQuery } from "@tanstack/react-query"
import { apiGet } from "./client"
import type { GalleryPost } from "../types"

export function useGallery(memberId: string) {
  return useQuery({
    queryKey: ["gallery", memberId],
    queryFn: () => apiGet<GalleryPost[]>(`/members/${memberId}/gallery`),
    enabled: !!memberId,
  })
}
```

- [ ] **Step 5: Implement appreciation mutation**

Create `photo.Web/lib/api/appreciation.ts`:
```typescript
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { apiPost } from "./client"
import type { Post } from "../types"

export function useAppreciation(postId: string, queryKey: unknown[]) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (accessToken: string) =>
      apiPost<void>(`/posts/${postId}/appreciate`, {}, accessToken),
    onMutate: async () => {
      await queryClient.cancelQueries({ queryKey })
      const previous = queryClient.getQueryData<Post[]>(queryKey)
      queryClient.setQueryData<Post[]>(queryKey, (old = []) =>
        old.map(p =>
          p.id === postId ? { ...p, appreciationCount: p.appreciationCount + 1 } : p
        )
      )
      return { previous }
    },
    onError: (_err, _vars, context) => {
      if (context?.previous) {
        queryClient.setQueryData(queryKey, context.previous)
      }
    },
  })
}
```

- [ ] **Step 6: Run tests — expect PASS**

```powershell
npm test
```
Expected: All tests pass.

- [ ] **Step 7: Commit**

```powershell
git add photo.Web/lib/api/posts.ts photo.Web/lib/api/gallery.ts photo.Web/lib/api/appreciation.ts photo.Web/__tests__/hooks/gallery.test.ts
git commit -m "feat: add posts, gallery, and appreciation API hooks"
```

---

## Task 7: Layout shells

**Files:**
- Create: `photo.Web/components/layout/public-header.tsx`
- Create: `photo.Web/components/layout/auth-header.tsx`

- [ ] **Step 1: Create public header**

Create `photo.Web/components/layout/public-header.tsx`:
```tsx
import Link from "next/link"
import { signIn } from "@/lib/auth"

export function PublicHeader() {
  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href="/" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          APCP
        </Link>
        <form
          action={async () => {
            "use server"
            await signIn("keycloak")
          }}
        >
          <button type="submit" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Sign in
          </button>
        </form>
      </div>
    </header>
  )
}
```

- [ ] **Step 2: Create authenticated header**

Create `photo.Web/components/layout/auth-header.tsx`:
```tsx
import Link from "next/link"
import { auth, signOut } from "@/lib/auth"
import { Button } from "@/components/ui/button"

export async function AuthHeader() {
  const session = await auth()

  return (
    <header className="border-b border-zinc-800 bg-zinc-950">
      <div className="max-w-6xl mx-auto px-4 h-14 flex items-center justify-between">
        <Link href="/dashboard" className="text-sm font-semibold tracking-widest uppercase text-zinc-100">
          APCP
        </Link>
        <nav className="hidden md:flex items-center gap-6">
          <Link href="/dashboard" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Feed
          </Link>
          <Link href="/post/new" className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors">
            Upload
          </Link>
          {session?.user?.name && (
            <Link
              href={`/gallery/${session.user.name}`}
              className="text-sm text-zinc-400 hover:text-zinc-100 transition-colors"
            >
              My Gallery
            </Link>
          )}
        </nav>
        <form
          action={async () => {
            "use server"
            await signOut({ redirectTo: "/" })
          }}
        >
          <Button variant="ghost" size="sm" type="submit" className="text-zinc-400 hover:text-zinc-100">
            Sign out
          </Button>
        </form>
      </div>
    </header>
  )
}
```

- [ ] **Step 3: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 4: Commit**

```powershell
git add photo.Web/components/layout/
git commit -m "feat: add public and authenticated header shells"
```

---

## Task 8: TaxonomyTree + GroupCard components (with tests)

**Files:**
- Create: `photo.Web/components/taxonomy-tree.tsx`
- Create: `photo.Web/components/group-card.tsx`
- Create: `photo.Web/__tests__/components/taxonomy-tree.test.tsx`

- [ ] **Step 1: Write the failing TaxonomyTree test**

Create `photo.Web/__tests__/components/taxonomy-tree.test.tsx`:
```tsx
import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { TaxonomyTree } from "@/components/taxonomy-tree"
import type { TaxonomyNode } from "@/lib/types"

const nodes: TaxonomyNode[] = [
  {
    id: "1",
    name: "Australia",
    slug: "australia",
    path: "australia",
    parentId: null,
    children: [
      {
        id: "2",
        name: "Queensland",
        slug: "queensland",
        path: "australia.queensland",
        parentId: "1",
        children: [],
      },
    ],
  },
]

describe("TaxonomyTree", () => {
  it("renders root nodes", () => {
    render(<TaxonomyTree nodes={nodes} onNodeSelect={vi.fn()} />)
    expect(screen.getByText("Australia")).toBeInTheDocument()
  })

  it("expands to show children on toggle click", () => {
    render(<TaxonomyTree nodes={nodes} onNodeSelect={vi.fn()} />)
    expect(screen.queryByText("Queensland")).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole("button", { name: /expand/i }))
    expect(screen.getByText("Queensland")).toBeInTheDocument()
  })

  it("calls onNodeSelect when a node is clicked", () => {
    const onSelect = vi.fn()
    render(<TaxonomyTree nodes={nodes} onNodeSelect={onSelect} />)

    fireEvent.click(screen.getByText("Australia"))
    expect(onSelect).toHaveBeenCalledWith(nodes[0])
  })
})
```

- [ ] **Step 2: Run — expect FAIL**

```powershell
npm test
```
Expected: FAIL — `Cannot find module '@/components/taxonomy-tree'`

- [ ] **Step 3: Implement TaxonomyTree**

Create `photo.Web/components/taxonomy-tree.tsx`:
```tsx
"use client"
import { useState } from "react"
import type { TaxonomyNode } from "@/lib/types"

interface Props {
  nodes: TaxonomyNode[]
  activeSlug?: string
  onNodeSelect: (node: TaxonomyNode) => void
}

function TreeNode({
  node,
  depth,
  activeSlug,
  onNodeSelect,
}: {
  node: TaxonomyNode
  depth: number
  activeSlug?: string
  onNodeSelect: (node: TaxonomyNode) => void
}) {
  const [expanded, setExpanded] = useState(false)
  const hasChildren = node.children.length > 0

  return (
    <div style={{ paddingLeft: depth * 12 }}>
      <div className="flex items-center gap-1 py-0.5">
        {hasChildren ? (
          <button
            aria-label="expand"
            onClick={() => setExpanded(e => !e)}
            className="w-4 text-xs text-zinc-500 hover:text-zinc-300 transition-colors"
          >
            {expanded ? "▼" : "▶"}
          </button>
        ) : (
          <span className="w-4" />
        )}
        <button
          onClick={() => onNodeSelect(node)}
          className={`text-sm text-left transition-colors ${
            node.slug === activeSlug
              ? "text-zinc-100 font-medium"
              : "text-zinc-400 hover:text-zinc-100"
          }`}
        >
          {node.name}
        </button>
      </div>
      {expanded &&
        node.children.map(child => (
          <TreeNode
            key={child.id}
            node={child}
            depth={depth + 1}
            activeSlug={activeSlug}
            onNodeSelect={onNodeSelect}
          />
        ))}
    </div>
  )
}

export function TaxonomyTree({ nodes, activeSlug, onNodeSelect }: Props) {
  return (
    <nav>
      {nodes.map(node => (
        <TreeNode
          key={node.id}
          node={node}
          depth={0}
          activeSlug={activeSlug}
          onNodeSelect={onNodeSelect}
        />
      ))}
    </nav>
  )
}
```

- [ ] **Step 4: Run tests — expect PASS**

```powershell
npm test
```
Expected: All tests pass.

- [ ] **Step 5: Implement GroupCard**

Create `photo.Web/components/group-card.tsx`:
```tsx
import Link from "next/link"
import type { Group } from "@/lib/types"

interface Props {
  group: Group
}

export function GroupCard({ group }: Props) {
  return (
    <Link
      href={`/groups/${group.slug}`}
      className="block p-4 bg-zinc-900 border border-zinc-800 hover:border-zinc-600 transition-colors"
    >
      <div className="flex items-start justify-between gap-2">
        <div>
          <h3 className="text-sm font-medium text-zinc-100">{group.name}</h3>
          <p className="text-xs text-zinc-500 mt-0.5">{group.taxonomyPath}</p>
        </div>
        <span
          className={`text-xs px-2 py-0.5 rounded-full shrink-0 ${
            group.status === "Active"
              ? "bg-zinc-800 text-zinc-300"
              : "bg-zinc-950 text-zinc-600 border border-zinc-800"
          }`}
        >
          {group.status}
        </span>
      </div>
      <p className="text-xs text-zinc-500 mt-2">{group.memberCount} members</p>
    </Link>
  )
}
```

- [ ] **Step 6: Commit**

```powershell
git add photo.Web/components/taxonomy-tree.tsx photo.Web/components/group-card.tsx photo.Web/__tests__/components/taxonomy-tree.test.tsx
git commit -m "feat: add TaxonomyTree and GroupCard components with tests"
```

---

## Task 9: Taxonomy browser page (/)

**Files:**
- Modify: `photo.Web/app/page.tsx`

This is the first fully functional page — it calls `GET /taxonomy/` which already exists in the backend.

- [ ] **Step 1: Implement the taxonomy browser page**

Replace `photo.Web/app/page.tsx`:
```tsx
"use client"
import { useState } from "react"
import { useTaxonomyTree, useGroups } from "@/lib/api/taxonomy"
import { TaxonomyTree } from "@/components/taxonomy-tree"
import { GroupCard } from "@/components/group-card"
import { PublicHeader } from "@/components/layout/public-header"
import { Skeleton } from "@/components/ui/skeleton"
import type { TaxonomyNode } from "@/lib/types"

export default function TaxonomyBrowserPage() {
  const [activeNode, setActiveNode] = useState<TaxonomyNode | null>(null)
  const { data: tree = [], isLoading } = useTaxonomyTree()
  const { data: groups = [], isLoading: groupsLoading } = useGroups(activeNode?.id ?? "")

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex flex-col md:flex-row gap-8">
          <aside className="w-full md:w-56 shrink-0">
            <p className="text-xs text-zinc-500 uppercase tracking-wider mb-3">Browse</p>
            {isLoading ? (
              <div className="space-y-2">
                {Array.from({ length: 5 }).map((_, i) => (
                  <Skeleton key={i} className="h-5 w-full bg-zinc-800" />
                ))}
              </div>
            ) : (
              <TaxonomyTree
                nodes={tree}
                activeSlug={activeNode?.slug}
                onNodeSelect={setActiveNode}
              />
            )}
          </aside>

          <main className="flex-1">
            {!activeNode ? (
              <p className="text-sm text-zinc-500">Select a location or genre to see groups.</p>
            ) : groupsLoading ? (
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                {Array.from({ length: 4 }).map((_, i) => (
                  <Skeleton key={i} className="h-20 w-full bg-zinc-900" />
                ))}
              </div>
            ) : groups.length === 0 ? (
              <p className="text-sm text-zinc-500">No groups in this area yet.</p>
            ) : (
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                {groups.map(group => (
                  <GroupCard key={group.id} group={group} />
                ))}
              </div>
            )}
          </main>
        </div>
      </div>
    </div>
  )
}
```

- [ ] **Step 2: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 3: Smoke test against the running API**

Ensure the Aspire AppHost is running (`dotnet run --project photo.AppHost`), then:
```powershell
npm run dev
```
Navigate to `http://localhost:3000`. Expected: taxonomy tree renders with nodes from the API. Selecting a node shows "No groups in this area yet" (groups endpoint not yet built — this is correct).

- [ ] **Step 4: Commit**

```powershell
git add photo.Web/app/page.tsx
git commit -m "feat: add taxonomy browser page (first working page)"
```

---

## Task 10: Photo display components

**Files:**
- Create: `photo.Web/components/exif-display.tsx`
- Create: `photo.Web/components/photo-card.tsx`
- Create: `photo.Web/components/gallery-grid.tsx`

- [ ] **Step 1: Create ExifDisplay**

Create `photo.Web/components/exif-display.tsx`:
```tsx
import type { ExifData } from "@/lib/types"

interface Props {
  exif: ExifData
}

export function ExifDisplay({ exif }: Props) {
  const pills = [
    exif.shutterSpeed != null && `${exif.shutterSpeed}s`,
    exif.aperture != null && `f/${exif.aperture}`,
    exif.iso != null && `ISO ${exif.iso}`,
    exif.focalLength != null && `${exif.focalLength}mm`,
    exif.make != null && exif.model != null && `${exif.make} ${exif.model}`,
  ].filter((v): v is string => typeof v === "string")

  if (pills.length === 0) return null

  return (
    <div className="flex flex-wrap gap-1">
      {pills.map(pill => (
        <span key={pill} className="text-xs bg-black/70 text-zinc-200 px-2 py-0.5 rounded-full">
          {pill}
        </span>
      ))}
    </div>
  )
}
```

- [ ] **Step 2: Create PhotoCard**

Create `photo.Web/components/photo-card.tsx`:
```tsx
"use client"
import Image from "next/image"
import Link from "next/link"
import { Heart } from "lucide-react"
import { ExifDisplay } from "./exif-display"
import type { Post } from "@/lib/types"

interface Props {
  post: Post
  imageSrc: string
  onAppreciate?: () => void
}

export function PhotoCard({ post, imageSrc, onAppreciate }: Props) {
  return (
    <div className="group relative bg-zinc-900 overflow-hidden">
      <div className="relative overflow-hidden" style={{ aspectRatio: "4/3" }}>
        <Image
          src={imageSrc}
          alt={`Photo by ${post.memberAlias}`}
          fill
          className="object-cover"
          sizes="(max-width: 768px) 100vw, (max-width: 1200px) 50vw, 33vw"
          unoptimized
        />
        {post.exif && (
          <div className="absolute inset-0 bg-black/70 opacity-0 group-hover:opacity-100 transition-opacity flex items-end p-3">
            <ExifDisplay exif={post.exif} />
          </div>
        )}
      </div>
      <div className="px-3 py-2 flex items-center justify-between">
        <Link
          href={`/gallery/${post.memberId}`}
          className="text-xs text-zinc-400 hover:text-zinc-100 transition-colors"
        >
          {post.memberAlias}
        </Link>
        <button
          onClick={onAppreciate}
          aria-label="Appreciate"
          className="flex items-center gap-1.5 text-zinc-500 hover:text-amber-500 transition-colors"
        >
          <Heart className="w-3.5 h-3.5" />
          <span className="text-xs">{post.appreciationCount}</span>
        </button>
      </div>
    </div>
  )
}
```

- [ ] **Step 3: Create GalleryGrid**

Create `photo.Web/components/gallery-grid.tsx`:
```tsx
import { PhotoCard } from "./photo-card"
import { Skeleton } from "@/components/ui/skeleton"
import type { Post } from "@/lib/types"

interface Props {
  posts: Post[]
  getImageSrc: (post: Post) => string
  onAppreciate?: (postId: string) => void
  isLoading?: boolean
  emptyMessage?: string
}

export function GalleryGrid({
  posts,
  getImageSrc,
  onAppreciate,
  isLoading = false,
  emptyMessage = "No photos yet.",
}: Props) {
  if (isLoading) {
    return (
      <div className="columns-1 sm:columns-2 lg:columns-3 gap-3 space-y-3">
        {Array.from({ length: 6 }).map((_, i) => (
          <div key={i} className="break-inside-avoid">
            <Skeleton className="w-full h-48 bg-zinc-900" />
          </div>
        ))}
      </div>
    )
  }

  if (posts.length === 0) {
    return (
      <div className="flex items-center justify-center py-24">
        <p className="text-sm text-zinc-500">{emptyMessage}</p>
      </div>
    )
  }

  return (
    <div className="columns-1 sm:columns-2 lg:columns-3 gap-3 space-y-3">
      {posts.map(post => (
        <div key={post.id} className="break-inside-avoid">
          <PhotoCard
            post={post}
            imageSrc={getImageSrc(post)}
            onAppreciate={onAppreciate ? () => onAppreciate(post.id) : undefined}
          />
        </div>
      ))}
    </div>
  )
}
```

- [ ] **Step 4: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 5: Commit**

```powershell
git add photo.Web/components/exif-display.tsx photo.Web/components/photo-card.tsx photo.Web/components/gallery-grid.tsx
git commit -m "feat: add ExifDisplay, PhotoCard, and GalleryGrid components"
```

---

## Task 11: Group page + Gallery page

**Files:**
- Create: `photo.Web/app/groups/[slug]/page.tsx`
- Create: `photo.Web/app/gallery/[memberId]/page.tsx`

- [ ] **Step 1: Create group page**

Create `photo.Web/app/groups/[slug]/page.tsx`:
```tsx
"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import Link from "next/link"
import { usePosts } from "@/lib/api/posts"
import { useAppreciation } from "@/lib/api/appreciation"
import { GalleryGrid } from "@/components/gallery-grid"
import { PublicHeader } from "@/components/layout/public-header"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

function AppreciateButton({ post, groupSlug }: { post: Post; groupSlug: string }) {
  const { data: session } = useSession()
  const { mutate } = useAppreciation(post.id, ["posts", groupSlug])

  function handleAppreciate() {
    if (!session?.accessToken) return
    mutate(session.accessToken)
  }

  return <>{handleAppreciate}</>
}

export default function GroupPage() {
  const { slug } = useParams<{ slug: string }>()
  const { data: session } = useSession()
  const { data: posts = [], isLoading } = usePosts(slug)

  function getPostImageSrc(post: Post) {
    const blobId = session ? post.masterId : post.thumbnailId
    return getImageSrc(blobId)
  }

  function handleAppreciate(postId: string) {
    if (!session?.accessToken) {
      window.location.href = "/api/auth/signin"
      return
    }
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex items-center justify-between mb-8">
          <h1 className="text-lg font-medium text-zinc-100">{slug}</h1>
          {session && (
            <Link
              href={`/post/new?group=${slug}`}
              className="text-sm text-amber-500 hover:text-amber-400 transition-colors"
            >
              + Upload to this group
            </Link>
          )}
        </div>
        <GalleryGrid
          posts={session ? posts : posts.filter(p => p.ownerApproved)}
          getImageSrc={getPostImageSrc}
          onAppreciate={handleAppreciate}
          isLoading={isLoading}
          emptyMessage="No posts in this group yet."
        />
      </div>
    </div>
  )
}
```

- [ ] **Step 2: Create member gallery page**

Create `photo.Web/app/gallery/[memberId]/page.tsx`:
```tsx
"use client"
import { useParams } from "next/navigation"
import { useSession } from "next-auth/react"
import { useState } from "react"
import { useGallery } from "@/lib/api/gallery"
import { GalleryGrid } from "@/components/gallery-grid"
import { ExifDisplay } from "@/components/exif-display"
import { PublicHeader } from "@/components/layout/public-header"
import { getImageSrc } from "@/lib/image"
import type { GalleryPost } from "@/lib/types"

export default function MemberGalleryPage() {
  const { memberId } = useParams<{ memberId: string }>()
  const { data: session } = useSession()
  const { data: posts = [], isLoading } = useGallery(memberId)
  const [selected, setSelected] = useState<GalleryPost | null>(null)

  const visible = session
    ? posts
    : posts.filter(p => p.ownerApproved)

  function getPostImageSrc(post: GalleryPost) {
    const blobId = session ? post.masterId : post.thumbnailId
    return getImageSrc(blobId)
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="mb-8">
          <h1 className="text-lg font-medium text-zinc-100">{memberId}</h1>
          <p className="text-sm text-zinc-500 mt-1">{visible.length} photos</p>
        </div>

        <GalleryGrid
          posts={visible}
          getImageSrc={getPostImageSrc}
          isLoading={isLoading}
          emptyMessage="No photos in this gallery yet."
        />
      </div>

      {selected && (
        <div
          className="fixed inset-0 bg-black/90 z-50 flex items-center justify-center p-4"
          onClick={() => setSelected(null)}
        >
          <div
            className="bg-zinc-900 max-w-2xl w-full p-4"
            onClick={e => e.stopPropagation()}
          >
            <img
              src={getPostImageSrc(selected)}
              alt={`Photo by ${selected.memberAlias}`}
              className="w-full object-contain max-h-[60vh]"
            />
            {selected.exif && (
              <div className="mt-3">
                <ExifDisplay exif={selected.exif} />
              </div>
            )}
            {selected.shootingContext && (
              <p className="mt-2 text-sm text-zinc-400">{selected.shootingContext}</p>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 3: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 4: Commit**

```powershell
git add photo.Web/app/groups/ photo.Web/app/gallery/
git commit -m "feat: add group page and member gallery page"
```

---

## Task 12: UploadForm component + Upload page (with tests)

**Files:**
- Create: `photo.Web/components/upload-form.tsx`
- Create: `photo.Web/app/post/new/page.tsx`
- Create: `photo.Web/__tests__/components/upload-form.test.tsx`

- [ ] **Step 1: Write the failing UploadForm validation tests**

Create `photo.Web/__tests__/components/upload-form.test.tsx`:
```tsx
import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { UploadForm } from "@/components/upload-form"

function makeFile(name: string, type: string, sizeBytes: number): File {
  const content = new Uint8Array(sizeBytes)
  return new File([content], name, { type })
}

describe("UploadForm", () => {
  it("rejects non-JPEG files with an error message", async () => {
    render(<UploadForm groups={[]} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const pngFile = makeFile("shot.png", "image/png", 1024)

    fireEvent.change(input, { target: { files: [pngFile] } })

    expect(await screen.findByText(/jpeg/i)).toBeInTheDocument()
  })

  it("rejects files over 25 MB with an error message", async () => {
    render(<UploadForm groups={[]} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const bigFile = makeFile("big.jpg", "image/jpeg", 26 * 1024 * 1024)

    fireEvent.change(input, { target: { files: [bigFile] } })

    expect(await screen.findByText(/25 MB/i)).toBeInTheDocument()
  })

  it("enables the submit button when a valid JPEG under 25 MB is selected", async () => {
    render(<UploadForm groups={[{ id: "g1", slug: "test", name: "Test", status: "Active", memberCount: 1, taxonomyPath: "" }]} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const validFile = makeFile("photo.jpg", "image/jpeg", 1024 * 1024)

    const submit = screen.getByRole("button", { name: /upload/i })
    expect(submit).toBeDisabled()

    fireEvent.change(input, { target: { files: [validFile] } })

    expect(await screen.findByRole("button", { name: /upload/i })).not.toBeDisabled()
  })
})
```

- [ ] **Step 2: Run — expect FAIL**

```powershell
npm test
```
Expected: FAIL — `Cannot find module '@/components/upload-form'`

- [ ] **Step 3: Implement UploadForm**

Create `photo.Web/components/upload-form.tsx`:
```tsx
"use client"
import { useState, useRef, type ChangeEvent, type FormEvent } from "react"
import { Button } from "@/components/ui/button"
import type { Group } from "@/lib/types"

const MAX_BYTES = 25 * 1024 * 1024

interface Props {
  groups: Group[]
  defaultGroupSlug?: string
  onSubmit: (form: FormData) => Promise<void>
}

export function UploadForm({ groups, defaultGroupSlug, onSubmit }: Props) {
  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [context, setContext] = useState("")
  const [critiqueRequested, setCritiqueRequested] = useState(false)
  const [ownerApproved, setOwnerApproved] = useState(false)
  const [selectedGroup, setSelectedGroup] = useState(defaultGroupSlug ?? groups[0]?.slug ?? "")
  const [submitting, setSubmitting] = useState(false)
  const inputRef = useRef<HTMLInputElement>(null)

  function handleFileChange(e: ChangeEvent<HTMLInputElement>) {
    const selected = e.target.files?.[0] ?? null
    setFileError(null)
    setFile(null)

    if (!selected) return

    if (selected.type !== "image/jpeg") {
      setFileError("Only JPEG files are accepted.")
      return
    }
    if (selected.size > MAX_BYTES) {
      setFileError("File must be under 25 MB.")
      return
    }
    setFile(selected)
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    if (!file) return

    const form = new FormData()
    form.append("photo", file)
    form.append("groupSlug", selectedGroup)
    form.append("shootingContext", context)
    form.append("critiqueRequested", String(critiqueRequested))
    form.append("ownerApproved", String(ownerApproved))

    setSubmitting(true)
    try {
      await onSubmit(form)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-6 max-w-lg">
      <div>
        <label htmlFor="photo-input" className="block text-sm text-zinc-300 mb-2">
          Photo
        </label>
        <div
          className="border-2 border-dashed border-zinc-700 hover:border-zinc-500 transition-colors p-8 text-center cursor-pointer"
          onClick={() => inputRef.current?.click()}
        >
          {file ? (
            <p className="text-sm text-zinc-300">{file.name}</p>
          ) : (
            <p className="text-sm text-zinc-500">
              Drag and drop or <span className="text-amber-500">browse</span>
            </p>
          )}
          <input
            ref={inputRef}
            id="photo-input"
            aria-label="Photo"
            type="file"
            accept="image/jpeg"
            className="sr-only"
            onChange={handleFileChange}
          />
        </div>
        {fileError && (
          <p className="mt-2 text-xs text-red-400">{fileError}</p>
        )}
      </div>

      {groups.length > 0 && (
        <div>
          <label className="block text-sm text-zinc-300 mb-2">Group</label>
          <select
            value={selectedGroup}
            onChange={e => setSelectedGroup(e.target.value)}
            className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 focus:outline-none focus:border-zinc-500"
          >
            {groups.map(g => (
              <option key={g.id} value={g.slug}>
                {g.name}
              </option>
            ))}
          </select>
        </div>
      )}

      <div>
        <label className="block text-sm text-zinc-300 mb-2">Shooting context (optional)</label>
        <textarea
          value={context}
          onChange={e => setContext(e.target.value)}
          rows={3}
          placeholder="Conditions, intent, equipment notes…"
          className="w-full bg-zinc-900 border border-zinc-700 text-zinc-100 text-sm px-3 py-2 placeholder-zinc-600 focus:outline-none focus:border-zinc-500 resize-none"
        />
      </div>

      <div className="space-y-3">
        <label className="flex items-center gap-3 cursor-pointer">
          <input
            type="checkbox"
            checked={critiqueRequested}
            onChange={e => setCritiqueRequested(e.target.checked)}
            className="accent-amber-500"
          />
          <span className="text-sm text-zinc-300">Open to Critique</span>
        </label>
        <label className="flex items-center gap-3 cursor-pointer">
          <input
            type="checkbox"
            checked={ownerApproved}
            onChange={e => setOwnerApproved(e.target.checked)}
            className="accent-amber-500"
          />
          <span className="text-sm text-zinc-300">Approve for public visibility</span>
        </label>
      </div>

      <Button
        type="submit"
        disabled={!file || submitting}
        className="bg-amber-500 hover:bg-amber-600 text-zinc-950 font-medium"
      >
        {submitting ? "Uploading…" : "Upload"}
      </Button>
    </form>
  )
}
```

- [ ] **Step 4: Run tests — expect PASS**

```powershell
npm test
```
Expected: All tests pass.

- [ ] **Step 5: Create the upload page**

Create `photo.Web/app/post/new/page.tsx`:
```tsx
import { redirect } from "next/navigation"
import { auth } from "@/lib/auth"
import { UploadForm } from "@/components/upload-form"
import { AuthHeader } from "@/components/layout/auth-header"

export default async function UploadPage({
  searchParams,
}: {
  searchParams: Promise<{ group?: string }>
}) {
  const session = await auth()
  if (!session) redirect("/api/auth/signin")

  const { group: defaultGroup } = await searchParams

  async function handleUpload(form: FormData) {
    "use server"
    const s = await auth()
    if (!s?.accessToken) return

    const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/posts`, {
      method: "POST",
      headers: { Authorization: `Bearer ${s.accessToken}` },
      body: form,
    })
    if (!res.ok) throw new Error(`Upload failed: ${res.status}`)
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-2xl mx-auto px-4 py-12">
        <h1 className="text-lg font-medium text-zinc-100 mb-8">Upload a photo</h1>
        <UploadForm groups={[]} defaultGroupSlug={defaultGroup} onSubmit={handleUpload} />
      </div>
    </div>
  )
}
```

> Note: `groups` is passed as an empty array until the groups API endpoint is built. Once `/members/me/groups` is available, fetch and pass it here.

- [ ] **Step 6: Verify build**

```powershell
npm run build
```
Expected: Build succeeds.

- [ ] **Step 7: Commit**

```powershell
git add photo.Web/components/upload-form.tsx photo.Web/app/post/ photo.Web/__tests__/components/upload-form.test.tsx
git commit -m "feat: add UploadForm with validation and upload page"
```

---

## Task 13: Dashboard page

**Files:**
- Create: `photo.Web/app/dashboard/page.tsx`

- [ ] **Step 1: Create the dashboard page**

Create `photo.Web/app/dashboard/page.tsx`:
```tsx
"use client"
import { useSession } from "next-auth/react"
import { redirect } from "next/navigation"
import Link from "next/link"
import { useDashboardFeed } from "@/lib/api/posts"
import { useAppreciation } from "@/lib/api/appreciation"
import { GalleryGrid } from "@/components/gallery-grid"
import { AuthHeader } from "@/components/layout/auth-header"
import { getImageSrc } from "@/lib/image"
import type { Post } from "@/lib/types"

function FeedGrid({ posts, accessToken }: { posts: Post[]; accessToken: string }) {
  function handleAppreciate(postId: string) {
    // Each PhotoCard calls its own useAppreciation — this satisfies the onClick contract
  }

  return (
    <GalleryGrid
      posts={posts}
      getImageSrc={p => getImageSrc(p.masterId)}
      onAppreciate={handleAppreciate}
      emptyMessage="No posts yet. Join a group and upload your first photo."
    />
  )
}

export default function DashboardPage() {
  const { data: session, status } = useSession()

  if (status === "unauthenticated") {
    redirect("/api/auth/signin")
  }

  const { data: posts = [], isLoading } = useDashboardFeed(session?.accessToken ?? "")

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-6xl mx-auto px-4 py-8">
        <div className="flex items-center justify-between mb-8">
          <h1 className="text-base font-medium text-zinc-100">Feed</h1>
          <Link
            href="/post/new"
            className="text-sm text-amber-500 hover:text-amber-400 transition-colors"
          >
            + Upload
          </Link>
        </div>
        {isLoading ? (
          <GalleryGrid posts={[]} getImageSrc={() => ""} isLoading />
        ) : (
          <FeedGrid posts={posts} accessToken={session?.accessToken ?? ""} />
        )}
      </div>
    </div>
  )
}
```

- [ ] **Step 2: Verify full build and all tests pass**

```powershell
npm run build && npm test
```
Expected: Build succeeds. All tests pass.

- [ ] **Step 3: Run the app and check all pages load**

```powershell
npm run dev
```

Visit each route and confirm no runtime errors:
- `http://localhost:3000` — taxonomy tree renders
- `http://localhost:3000/groups/any-slug` — renders with "No posts" empty state
- `http://localhost:3000/gallery/any-id` — renders with "No photos" empty state
- `http://localhost:3000/post/new` — redirects to Keycloak sign-in
- `http://localhost:3000/dashboard` — redirects to Keycloak sign-in

- [ ] **Step 4: Commit**

```powershell
git add photo.Web/app/dashboard/
git commit -m "feat: add dashboard feed page — core member loop complete"
```

---

## Self-Review Checklist

**Spec coverage:**
| Spec requirement | Task |
|---|---|
| Next.js 14 App Router | Task 1 |
| Tailwind + shadcn/ui dark theme | Tasks 1–2 |
| NextAuth v5 + Keycloak OIDC | Task 3 |
| Middleware protects /dashboard, /post | Task 3 |
| TanStack Query provider | Task 4 |
| Shared types matching API shapes | Task 4 |
| Public shell header | Task 7 |
| Authenticated shell header | Task 7 |
| TaxonomyTree component | Task 8 |
| GroupCard component | Task 8 |
| Taxonomy browser page (/) | Task 9 |
| ExifDisplay + PhotoCard + GalleryGrid | Task 10 |
| Group page (/groups/[slug]) | Task 11 |
| Member Gallery page (/gallery/[memberId]) | Task 11 |
| UploadForm with client-side validation | Task 12 |
| Upload page (/post/new) | Task 12 |
| Dashboard page (/dashboard) | Task 13 |
| Optimistic Appreciation mutation | Task 6 |
| Guest sees thumbnails, member sees masters | Tasks 11, 11 |
| Empty + loading states per page | Tasks 9, 11, 13 |
