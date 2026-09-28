import Link from "next/link"
import { notFound, redirect } from "next/navigation"
import { auth } from "@/lib/auth"
import { serverApi } from "@/lib/api/server"
import { AuthHeader } from "@/components/layout/auth-header"
import { AddVersionPanel } from "@/components/add-version-panel"
import { VersionHistory } from "@/components/version-history"
import { DeleteWithCost } from "@/components/delete-with-cost"
import type { Work } from "@/lib/types"

// Owner-only: the API answers 403/404 for anyone else's Work, which lands here as not-found.
export default async function StudioWorkPage({ params }: { params: Promise<{ id: string }> }) {
  const session = await auth()
  if (!session) redirect("/api/auth/signin")

  const { id } = await params
  const work = await serverApi<Work>(`/works/${id}`)
  if (!work) notFound()

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-4xl mx-auto px-4 py-8 space-y-8">
        <div>
          <Link href="/studio" className="text-xs text-zinc-500 hover:text-zinc-300">← Studio</Link>
          <h1 className="text-lg font-medium text-zinc-100 mt-2">Versions</h1>
          <p className="text-sm text-zinc-500 mt-1">
            {work.versions.length} {work.versions.length === 1 ? "Version" : "Versions"} · the newest is the current Version
          </p>
          {work.shootingContext && (
            <p className="text-sm text-zinc-400 mt-3 whitespace-pre-line">{work.shootingContext}</p>
          )}
        </div>

        <VersionHistory
          versions={work.versions}
          currentNumber={work.currentVersion.number}
          actions={version => <DeleteWithCost workId={work.id} versionId={version.id} label="Delete Version" />}
        />

        <section className="space-y-3">
          <h2 className="text-sm font-medium text-zinc-100">Add a Version</h2>
          <p className="text-xs text-zinc-500">
            Upload a new edit of this photo. Existing Posts keep the Version they were Posted with.
          </p>
          <AddVersionPanel workId={work.id} nextNumber={work.nextVersionNumber} />
        </section>

        <section className="pt-6 border-t border-zinc-800 space-y-2">
          <h2 className="text-sm font-medium text-zinc-100">Delete this Work</h2>
          <p className="text-xs text-zinc-500">
            Removes every Version and every Post of it from the site. Files on your computer are not affected.
          </p>
          <DeleteWithCost workId={work.id} label="Delete Work" />
        </section>
      </div>
    </div>
  )
}
