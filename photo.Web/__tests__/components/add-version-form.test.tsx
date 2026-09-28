import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { AddVersionForm } from "@/components/add-version-form"

function makeFile(name: string, type: string, sizeBytes: number): File {
  return new File([new Uint8Array(sizeBytes)], name, { type })
}

describe("AddVersionForm", () => {
  it("names the Version it will add and stays disabled until a JPEG is chosen", () => {
    render(<AddVersionForm nextNumber={3} onSubmit={vi.fn()} />)

    expect(screen.getByRole("button", { name: "Add Version 3" })).toBeDisabled()
  })

  it("rejects non-JPEG files", async () => {
    render(<AddVersionForm nextNumber={2} onSubmit={vi.fn()} />)

    fireEvent.change(screen.getByLabelText(/photo for version 2/i), {
      target: { files: [makeFile("shot.png", "image/png", 1024)] },
    })

    expect(await screen.findByText(/jpeg/i)).toBeInTheDocument()
    expect(screen.getByRole("button", { name: "Add Version 2" })).toBeDisabled()
  })

  it("sends the photo and Version Note, and shows a server error", async () => {
    const onSubmit = vi.fn().mockResolvedValue({ ok: false, error: "You can only add Versions to your own Works." })
    render(<AddVersionForm nextNumber={2} onSubmit={onSubmit} />)

    fireEvent.change(screen.getByLabelText(/photo for version 2/i), {
      target: { files: [makeFile("edit.jpg", "image/jpeg", 1024)] },
    })
    fireEvent.change(screen.getByLabelText(/version note/i), { target: { value: "Pulled highlights back" } })
    fireEvent.click(screen.getByRole("button", { name: "Add Version 2" }))

    expect(await screen.findByRole("alert")).toHaveTextContent("You can only add Versions to your own Works.")
    const form = onSubmit.mock.calls[0][0] as FormData
    expect(form.get("versionNote")).toBe("Pulled highlights back")
    expect(form.get("photo")).toBeInstanceOf(File)
  })
})
