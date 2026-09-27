import { test, expect } from "../fixtures/public-api"
import { shutterbugGallery } from "../fixtures/data"
import { imagesLoaded } from "../support/images"

const url = `/gallery/${shutterbugGallery.memberId}`

test.beforeEach(async ({ stubApi }) => {
  await stubApi({ galleries: { [shutterbugGallery.memberId]: shutterbugGallery } })
})

test("guest sees the Exhibited Works in gallery order", async ({ page }) => {
  await page.goto(url)

  await expect(page.getByRole("heading", { name: "shutterbug’s Gallery" })).toBeVisible()
  await expect(page.getByText("3 Works")).toBeVisible()
  await expect(page.getByRole("button", { name: /^Open Work/ })).toHaveText(["", "", ""])
  await expect(page.getByRole("button", { name: /^Open Work/ }).first()).toHaveAccessibleName("Open Work 1")
})

test("opening a Work shows its EXIF and Shooting Context, Escape closes it", async ({ page }) => {
  await page.goto(url)

  await page.getByRole("button", { name: "Open Work 1" }).click()
  const dialog = page.getByRole("dialog", { name: "Exhibited Work" })
  await expect(dialog).toBeVisible()
  await expect(dialog).toContainText("ISO 400")
  await expect(dialog).toContainText("f/5.6")
  await expect(dialog).toContainText("Canon EOS R5")
  await expect(dialog).toContainText("Fog lifting over the lagoon at 6am")

  await page.keyboard.press("Escape")
  await expect(dialog).toBeHidden()
})

test("gallery grid and open Work @visual", async ({ page }) => {
  await page.goto(url)
  await expect(page.getByRole("heading", { name: "shutterbug’s Gallery" })).toBeVisible()
  await imagesLoaded(page)
  await expect(page).toHaveScreenshot("gallery--grid.png")

  await page.getByRole("button", { name: "Open Work 1" }).click()
  const dialog = page.getByRole("dialog", { name: "Exhibited Work" })
  await imagesLoaded(page)
  await expect(dialog).toHaveScreenshot("gallery--lightbox.png")
})
