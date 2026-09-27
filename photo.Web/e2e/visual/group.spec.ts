import { test, expect } from "../fixtures/public-api"
import { seqBirds, seqBirdsPosts } from "../fixtures/data"
import { imagesLoaded } from "../support/images"

test.beforeEach(async ({ stubApi }) => {
  await stubApi({ groups: { [seqBirds.id]: seqBirds }, groupPosts: { [seqBirds.id]: seqBirdsPosts } })
})

test("guest sees a Group's Posts but cannot join", async ({ page }) => {
  await page.goto(`/groups/${seqBirds.id}`)

  await expect(page.getByRole("heading", { name: "SEQ Bird Watchers" })).toBeVisible()
  await expect(page.getByText("Queensland · Birds · 18 members")).toBeVisible()
  await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible()
  await expect(page.getByRole("button", { name: "Join group" })).toHaveCount(0)

  for (const post of seqBirdsPosts) {
    await expect(page.getByRole("link", { name: post.memberAlias, exact: true })).toBeVisible()
  }
  // Guests are served Thumbnails, never Masters.
  const sources = await page.locator("img").evaluateAll(imgs => imgs.map(i => (i as HTMLImageElement).getAttribute("src")))
  expect(sources.every(src => src?.includes("-thumb.jpg"))).toBe(true)
})

test("a Post card links to its Post page", async ({ page }) => {
  await page.goto(`/groups/${seqBirds.id}`)

  await expect(page.locator(`a[href="/post/${seqBirdsPosts[0].id}"]`)).toBeVisible()
})

test("public group page @visual", async ({ page }) => {
  await page.goto(`/groups/${seqBirds.id}`)
  await expect(page.getByRole("heading", { name: "SEQ Bird Watchers" })).toBeVisible()
  await imagesLoaded(page)

  await expect(page).toHaveScreenshot("group--guest.png")
})
