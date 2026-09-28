import Link from "next/link"
import { notFound, redirect } from "next/navigation"
import { auth } from "@/lib/auth"
import { serverApi } from "@/lib/api/server"
import { AuthHeader } from "@/components/layout/auth-header"
import { ResolveReportButton } from "@/components/moderation"
import type { Group, Report } from "@/lib/types"

// Group Admins of this Group and the Site Admin only; the API answers 403 to anyone else.
export default async function GroupReportsPage({ params }: { params: Promise<{ id: string }> }) {
  const session = await auth()
  if (!session) redirect("/api/auth/signin")

  const { id } = await params
  const [group, reports] = await Promise.all([
    serverApi<Group>(`/groups/${id}`),
    serverApi<Report[]>(`/admin/groups/${id}/reports`),
  ])
  if (!group || !reports) notFound()

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-3xl mx-auto px-4 py-8 space-y-6">
        <div>
          <Link href={`/groups/${id}`} className="text-xs text-zinc-500 hover:text-zinc-300">← {group.name}</Link>
          <h1 className="text-lg font-medium text-zinc-100 mt-2">Reports</h1>
          <p className="text-sm text-zinc-500 mt-1">
            {reports.length === 0 ? "Nothing waiting." : `${reports.length} open ${reports.length === 1 ? "Report" : "Reports"}`}
          </p>
        </div>

        <ol className="space-y-4">
          {reports.map(r => (
            <li key={r.id} className="bg-zinc-900 border border-zinc-800 p-4 space-y-2">
              <p className="text-sm text-zinc-200">
                {r.target === "critique" ? "A Critique on " : ""}
                <Link href={`/post/${r.postId}`} className="text-amber-500 hover:text-amber-400">this Post</Link>
                <span className="text-zinc-500">
                  {" "}· reported by {r.reporterAlias} on{" "}
                  {new Date(r.reportedAt).toLocaleDateString("en-AU", { day: "numeric", month: "short", year: "numeric" })}
                </span>
              </p>
              <p className="text-sm text-zinc-400 whitespace-pre-line">{r.reason}</p>
              <ResolveReportButton groupId={id} reportId={r.id} />
            </li>
          ))}
        </ol>
      </div>
    </div>
  )
}
