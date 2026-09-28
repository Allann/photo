import { describe, it, expect } from "vitest"
import { describeDeletionCost } from "@/lib/deletion-cost"
import type { DeletionCost } from "@/lib/types"

const cost = (groups: DeletionCost["groups"], deletesWork = false): DeletionCost => ({
  versions: 1,
  posts: groups.reduce((n, g) => n + g.posts, 0),
  critiques: groups.reduce((n, g) => n + g.critiques, 0),
  appreciations: 0,
  groups,
  deletesWork,
})

describe("describeDeletionCost", () => {
  it("names the Posts and Critiques removed from one Group", () => {
    expect(describeDeletionCost(cost([{ groupId: "g", groupName: "Brisbane Birders", posts: 1, critiques: 3 }]))).toBe(
      "This removes 1 Post and 3 Critiques from Brisbane Birders."
    )
  })

  it("lists every affected Group, leaving out Critiques where there are none", () => {
    const summary = describeDeletionCost(
      cost([
        { groupId: "a", groupName: "Brisbane Birders", posts: 2, critiques: 1 },
        { groupId: "b", groupName: "Gold Coast Street", posts: 1, critiques: 0 },
      ])
    )
    expect(summary).toBe("This removes 2 Posts and 1 Critique from Brisbane Birders and 1 Post from Gold Coast Street.")
  })

  it("says when nothing Posted is affected", () => {
    expect(describeDeletionCost(cost([]))).toBe("No Posts are affected.")
  })

  it("warns that deleting the only Version deletes the Work", () => {
    expect(describeDeletionCost(cost([], true))).toMatch(/^This is the Work's only Version, so the Work is deleted too\./)
  })
})
