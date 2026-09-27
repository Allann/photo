import { test, expect } from "../fixtures/public-api"

for (const path of ["/studio", "/studio/share", "/account", "/dashboard"]) {
  test(`guest is sent to sign in from ${path}`, async ({ page, stubApi }) => {
    await stubApi({})

    await page.goto(path)

    await expect(page).toHaveURL(/\/api\/auth\/signin/)
  })
}
