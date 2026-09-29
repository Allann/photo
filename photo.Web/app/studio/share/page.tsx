import { requireSession } from "@/lib/require-session"
import { serverApi } from "@/lib/api/server"
import { AuthHeader } from "@/components/layout/auth-header"
import { ShareWorkForm } from "@/components/share-work-form"
import type { Group } from "@/lib/types"

export default async function SharePage({
  searchParams,
}: {
  searchParams: Promise<{ group?: string }>
}) {
  const { group } = await searchParams
  await requireSession(group ? `/studio/share?group=${encodeURIComponent(group)}` : "/studio/share")
  const groups = (await serverApi<Group[]>("/members/me/groups")) ?? []

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-2xl mx-auto px-4 py-12">
        <h1 className="text-lg font-medium text-zinc-100 mb-2">Share a photo</h1>
        <p className="text-sm text-zinc-500 mb-8">
          It becomes a Work in your Studio. Only you can see it until you Post it to a Group or Exhibit it.
        </p>
        <ShareWorkForm groups={groups} defaultGroupId={group} />
      </div>
    </div>
  )
}
