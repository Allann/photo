import { redirect } from "next/navigation"
import { auth } from "@/lib/auth"
import { AuthHeader } from "@/components/layout/auth-header"
import { ShareWorkForm } from "@/components/share-work-form"

export default async function SharePage() {
  const session = await auth()
  if (!session) redirect("/api/auth/signin")

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-2xl mx-auto px-4 py-12">
        <h1 className="text-lg font-medium text-zinc-100 mb-2">Share a photo</h1>
        <p className="text-sm text-zinc-500 mb-8">
          It becomes a Work in your Studio. Only you can see it until you Post it to a Group or Exhibit it.
        </p>
        <ShareWorkForm />
      </div>
    </div>
  )
}
