import { render, screen, fireEvent } from "@testing-library/react"
import { describe, it, expect, vi } from "vitest"
import { UploadForm } from "@/components/upload-form"
import type { Group } from "@/lib/types"

function makeFile(name: string, type: string, sizeBytes: number): File {
  const content = new Uint8Array(sizeBytes)
  return new File([content], name, { type })
}

describe("UploadForm", () => {
  it("rejects non-JPEG files with an error message", async () => {
    render(<UploadForm onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const pngFile = makeFile("shot.png", "image/png", 1024)

    fireEvent.change(input, { target: { files: [pngFile] } })

    expect(await screen.findByText(/jpeg/i)).toBeInTheDocument()
  })

  it("rejects files over 25 MB with an error message", async () => {
    render(<UploadForm onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const bigFile = makeFile("big.jpg", "image/jpeg", 26 * 1024 * 1024)

    fireEvent.change(input, { target: { files: [bigFile] } })

    expect(await screen.findByText(/25 MB/i)).toBeInTheDocument()
  })

  it("enables the submit button when a valid JPEG under 25 MB is selected", async () => {
    render(<UploadForm onSubmit={vi.fn()} />)
    const input = screen.getByLabelText(/photo/i)
    const validFile = makeFile("photo.jpg", "image/jpeg", 1024 * 1024)

    const submit = screen.getByRole("button", { name: /share/i })
    expect(submit).toBeDisabled()

    fireEvent.change(input, { target: { files: [validFile] } })

    expect(await screen.findByRole("button", { name: /share/i })).not.toBeDisabled()
  })

  it("sends the photo and shooting context, and shows a server error", async () => {
    const onSubmit = vi.fn().mockResolvedValue({ ok: false, error: "Only JPEG images are accepted." })
    render(<UploadForm onSubmit={onSubmit} />)

    fireEvent.change(screen.getByLabelText(/photo/i), {
      target: { files: [makeFile("photo.jpg", "image/jpeg", 1024)] },
    })
    fireEvent.change(screen.getByLabelText(/shooting context/i), { target: { value: "Fog at dawn" } })
    fireEvent.click(screen.getByRole("button", { name: /share/i }))

    expect(await screen.findByRole("alert")).toHaveTextContent("Only JPEG images are accepted.")
    const form = onSubmit.mock.calls[0][0] as FormData
    expect(form.get("shootingContext")).toBe("Fog at dawn")
    expect(form.get("photo")).toBeInstanceOf(File)
  })

  it("offers the Member's Groups and passes the Post choice with its flags", async () => {
    const groups: Group[] = [
      { id: "g1", name: "SEQ Bird Watchers", status: "Active", memberCount: 3, taxonomyPath: "SE Qld", taxonomyNodeIds: [], isMember: true },
      { id: "g2", name: "Old Club", status: "Archived", memberCount: 0, taxonomyPath: "Qld", taxonomyNodeIds: [], isMember: true },
    ]
    const onSubmit = vi.fn().mockResolvedValue({ ok: true })
    render(<UploadForm groups={groups} onSubmit={onSubmit} />)

    const picker = screen.getByLabelText(/post to a group/i)
    expect(screen.queryByRole("option", { name: "Old Club" })).not.toBeInTheDocument()
    fireEvent.change(picker, { target: { value: "g1" } })
    fireEvent.click(screen.getByLabelText(/request critique/i))
    fireEvent.change(screen.getByLabelText(/photo/i), {
      target: { files: [makeFile("photo.jpg", "image/jpeg", 1024)] },
    })
    fireEvent.click(screen.getByRole("button", { name: /share/i }))

    await vi.waitFor(() => expect(onSubmit).toHaveBeenCalled())
    expect(onSubmit.mock.calls[0][1]).toEqual({ groupId: "g1", critiqueRequested: true, ownerApproved: false })
  })
})
