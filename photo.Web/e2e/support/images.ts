import { expect, type Page } from "@playwright/test"

/** Waits until every rendered <img> has decoded, so screenshots never catch a half-loaded image. */
export async function imagesLoaded(page: Page) {
  await expect
    .poll(() => page.locator("img").evaluateAll(imgs => imgs.every(i => (i as HTMLImageElement).complete && (i as HTMLImageElement).naturalWidth > 0)))
    .toBe(true)
}
