import type { DeletionCost } from "@/lib/types"

const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? "" : "s"}`

/**
 * The confirmation sentence for a deletion, e.g.
 * "This removes 1 Post and 3 Critiques from Brisbane Birders."
 */
export function describeDeletionCost(cost: DeletionCost): string {
  const parts = cost.groups.map(g =>
    g.critiques > 0
      ? `${plural(g.posts, "Post")} and ${plural(g.critiques, "Critique")} from ${g.groupName}`
      : `${plural(g.posts, "Post")} from ${g.groupName}`
  )
  const removes =
    parts.length === 0
      ? "No Posts are affected."
      : `This removes ${parts.length === 1 ? parts[0] : `${parts.slice(0, -1).join(", ")} and ${parts[parts.length - 1]}`}.`
  return cost.deletesWork ? `This is the Work's only Version, so the Work is deleted too. ${removes}` : removes
}
