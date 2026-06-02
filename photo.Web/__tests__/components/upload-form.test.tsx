import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { UploadForm } from "@/components/upload-form"
import type { Group } from "@/lib/types"

function makeFile(name: string, type: string, sizeBytes: number): File {
  const content = new Uint8Array(sizeBytes)
  return new File([content], name, { type })
}

const mockGroups: Group[] = [
  {
    id: "g1",
    slug: "test-group",
    name: "Test Group",
    status: "Active",
    memberCount: 5,
    taxonomyPath: "Australia",
  },
]

describe("UploadForm", () => {
  it("rejects non-JPEG files with an error message", async () => {
    render(<UploadForm groups={[]} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const pngFile = makeFile("shot.png", "image/png", 1024)

    fireEvent.change(input, { target: { files: [pngFile] } })

    expect(await screen.findByText(/jpeg/i)).toBeInTheDocument()
  })

  it("rejects files over 25 MB with an error message", async () => {
    render(<UploadForm groups={[]} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const bigFile = makeFile("big.jpg", "image/jpeg", 26 * 1024 * 1024)

    fireEvent.change(input, { target: { files: [bigFile] } })

    expect(await screen.findByText(/25 MB/i)).toBeInTheDocument()
  })

  it("enables the submit button when a valid JPEG under 25 MB is selected", async () => {
    render(<UploadForm groups={mockGroups} onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const validFile = makeFile("photo.jpg", "image/jpeg", 1024 * 1024)

    const submit = screen.getByRole("button", { name: /upload/i })
    expect(submit).toBeDisabled()

    fireEvent.change(input, { target: { files: [validFile] } })

    expect(await screen.findByRole("button", { name: /upload/i })).not.toBeDisabled()
  })
})
