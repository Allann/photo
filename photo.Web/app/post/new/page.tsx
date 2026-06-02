import { redirect } from "next/navigation"
import { auth } from "@/lib/auth"
import { UploadForm } from "@/components/upload-form"
import { AuthHeader } from "@/components/layout/auth-header"

export default async function UploadPage({
  searchParams,
}: {
  searchParams: Promise<{ group?: string }>
}) {
  const session = await auth()
  if (!session) redirect("/api/auth/signin")

  const { group: defaultGroup } = await searchParams

  async function handleUpload(form: FormData) {
    "use server"
    const s = await auth()
    if (!s?.accessToken) return

    const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/posts`, {
      method: "POST",
      headers: { Authorization: `Bearer ${s.accessToken}` },
      body: form,
    })
    if (!res.ok) throw new Error(`Upload failed: ${res.status}`)
  }

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-2xl mx-auto px-4 py-12">
        <h1 className="text-lg font-medium text-zinc-100 mb-8">Upload a photo</h1>
        <UploadForm groups={[]} defaultGroupSlug={defaultGroup} onSubmit={handleUpload} />
      </div>
    </div>
  )
}
