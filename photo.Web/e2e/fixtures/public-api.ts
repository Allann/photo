import { readFileSync } from "node:fs"
import path from "node:path"
import { test as base, type Page } from "@playwright/test"
import type { Gallery, Group, Post, TaxonomyNode } from "../../lib/types"

const images = path.join(__dirname, "images")
const imageFor = (blobId: string) =>
  readFileSync(path.join(images, blobId.includes("reef") ? "reef.jpg" : blobId.includes("forest") ? "forest.jpg" : "dawn.jpg"))

/** Deterministic data served in place of the API. Only what a spec sets is answered; the rest is 404. */
export interface ApiStubs {
  taxonomy?: TaxonomyNode[]
  groupsByNode?: Record<string, Group[]>
  groups?: Record<string, Group>
  groupPosts?: Record<string, Post[]>
  galleries?: Record<string, Gallery>
}

/**
 * Stubs the web app's boundaries in the browser: /backend (API rewrite), /img (image proxy)
 * and /api/auth/session (a guest). Specs never reach a real API, database or Keycloak.
 */
async function stubBoundaries(page: Page, stubs: ApiStubs) {
  // Auth.js answers `null` for a guest.
  await page.route("**/api/auth/session", route => route.fulfill({ contentType: "application/json", body: "null" }))

  await page.route("**/img/**", route =>
    route.fulfill({ contentType: "image/jpeg", body: imageFor(new URL(route.request().url()).pathname) }))

  await page.route("**/backend/**", route => {
    const url = new URL(route.request().url())
    const p = url.pathname.replace(/^\/backend/, "")
    let m: RegExpMatchArray | null

    if (p === "/taxonomy/" && stubs.taxonomy) return route.fulfill({ json: stubs.taxonomy })
    if (p === "/groups" || p === "/groups/") {
      const node = url.searchParams.get("taxonomyNodeId") ?? ""
      return route.fulfill({ json: stubs.groupsByNode?.[node] ?? [] })
    }
    if ((m = p.match(/^\/groups\/([^/]+)\/posts$/))) return route.fulfill({ json: stubs.groupPosts?.[m[1]] ?? [] })
    if ((m = p.match(/^\/groups\/([^/]+)$/)) && stubs.groups?.[m[1]]) return route.fulfill({ json: stubs.groups[m[1]] })
    if ((m = p.match(/^\/members\/([^/]+)\/gallery$/)) && stubs.galleries?.[m[1]])
      return route.fulfill({ json: stubs.galleries[m[1]] })

    return route.fulfill({ status: 404, json: "Not stubbed" })
  })
}

export const test = base.extend<{ stubApi: (stubs: ApiStubs) => Promise<void> }>({
  // Named `provide` rather than Playwright's usual `use`, which the React hooks lint rule misreads.
  stubApi: async ({ page }, provide) => {
    await provide(stubs => stubBoundaries(page, stubs))
  },
})

export { expect } from "@playwright/test"
