import { test, expect } from "../fixtures/public-api"
import { qldMacro, seqBirds, taxonomy } from "../fixtures/data"

test.beforeEach(async ({ stubApi }) => {
  await stubApi({
    taxonomy,
    groupsByNode: { "n-birds": [seqBirds], "n-qld": [qldMacro, seqBirds] },
  })
})

test("guest browses the taxonomy and sees the Groups on a node", async ({ page }) => {
  await page.goto("/")

  await expect(page.getByText("Select a location or genre to see groups.")).toBeVisible()
  await page.getByRole("button", { name: "Birds", exact: true }).click()

  const card = page.getByRole("link", { name: /SEQ Bird Watchers/ })
  await expect(card).toBeVisible()
  await expect(card).toHaveAttribute("href", "/groups/g-seq-birds")
  await expect(card).toContainText("18 members")
  await expect(page.getByRole("link", { name: /Photos from Birds and everywhere within it/ })).toHaveAttribute("href", "/feed/birds")
})

test("expanding a node reveals its children", async ({ page }) => {
  await page.goto("/")

  const expand = page.getByRole("button", { name: "Expand Australia" })
  await expect(expand).toHaveAttribute("aria-expanded", "false")
  await expand.click()

  await expect(page.getByRole("button", { name: "Collapse Australia" })).toHaveAttribute("aria-expanded", "true")
  await page.getByRole("button", { name: "Queensland", exact: true }).click()
  await expect(page.getByRole("link", { name: /Queensland Macro Society/ })).toContainText("Dormant")
})

test("taxonomy with a selected node @visual", async ({ page }) => {
  await page.goto("/")
  await page.getByRole("button", { name: "Expand Australia" }).click()
  await page.getByRole("button", { name: "Queensland", exact: true }).click()
  await expect(page.getByRole("link", { name: /Queensland Macro Society/ })).toBeVisible()

  await expect(page).toHaveScreenshot("taxonomy--queensland-selected.png")
})
