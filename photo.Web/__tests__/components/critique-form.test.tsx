import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { CritiqueForm } from "@/components/critique-form"
import type { CritiqueCriterion } from "@/lib/types"

const criteria: CritiqueCriterion[] = [
  { code: "exposure", label: "Exposure", type: "technical", sortOrder: 1 },
  { code: "composition", label: "Composition", type: "subjective", sortOrder: 2 },
]

describe("CritiqueForm", () => {
  it("groups criteria into Technical and Subjective Scores", () => {
    render(<CritiqueForm criteria={criteria} onSubmit={vi.fn()} />)

    expect(screen.getByRole("group", { name: /technical scores/i })).toHaveTextContent("Exposure")
    expect(screen.getByRole("group", { name: /subjective scores/i })).toHaveTextContent("Composition")
  })

  it("stays disabled until every criterion is scored", () => {
    render(<CritiqueForm criteria={criteria} onSubmit={vi.fn()} />)
    const submit = screen.getByRole("button", { name: /submit critique/i })

    fireEvent.click(screen.getByRole("radio", { name: "Exposure 6" }))
    expect(submit).toBeDisabled()

    fireEvent.click(screen.getByRole("radio", { name: "Composition 0" }))
    expect(submit).not.toBeDisabled()
  })

  it("sends one score per criterion and the text, and shows a server error", async () => {
    const onSubmit = vi.fn().mockResolvedValue({ ok: false, error: "You have already Critiqued this Post." })
    render(<CritiqueForm criteria={criteria} onSubmit={onSubmit} />)

    fireEvent.click(screen.getByRole("radio", { name: "Exposure 8" }))
    fireEvent.click(screen.getByRole("radio", { name: "Composition 3" }))
    fireEvent.change(screen.getByLabelText(/comments/i), { target: { value: "Crop tighter." } })
    fireEvent.click(screen.getByRole("button", { name: /submit critique/i }))

    expect(await screen.findByRole("alert")).toHaveTextContent("You have already Critiqued this Post.")
    expect(onSubmit).toHaveBeenCalledWith({
      scores: [
        { criterion: "exposure", score: 8 },
        { criterion: "composition", score: 3 },
      ],
      text: "Crop tighter.",
    })
  })
})
