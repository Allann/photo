import { redirect } from "next/navigation"
import { requireSession } from "@/lib/require-session"
import { signInPath } from "@/lib/sign-in"
import { serverApi } from "@/lib/api/server"
import { AuthHeader } from "@/components/layout/auth-header"
import { DataExportPanel, DeleteAccountPanel } from "@/components/account-privacy"
import { PaidTierRequest } from "@/components/paid-tier-request"
import type { DataExportStatus, MemberProfile } from "@/lib/types"

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString("en-AU", { day: "numeric", month: "long", year: "numeric" })
}

export default async function AccountPage() {
  await requireSession("/account")

  const me = await serverApi<MemberProfile>("/members/me")
  if (!me) redirect(signInPath("/account"))
  const latestExport = await serverApi<DataExportStatus>("/members/me/data-export")

  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      <div className="max-w-2xl mx-auto px-4 py-12 space-y-8">
        <h1 className="text-lg font-medium text-zinc-100">Account</h1>

        <dl className="grid grid-cols-[10rem_1fr] gap-y-3 text-sm">
          <dt className="text-zinc-500">Alias</dt>
          <dd className="text-zinc-100">{me.alias}</dd>
          <dt className="text-zinc-500">Email</dt>
          <dd className="text-zinc-100">{me.email}</dd>
          <dt className="text-zinc-500">Tier</dt>
          <dd data-testid="member-tier">
            {me.tier === "Paid" ? (
              <span className="text-amber-500">Paid Tier</span>
            ) : (
              <span className="text-zinc-100">Free Tier</span>
            )}
            {me.tier === "Paid" && me.paidTierSince && (
              <span className="text-zinc-500"> · since {formatDate(me.paidTierSince)}</span>
            )}
            {me.tier === "Free" && me.paidTierEndedAt && (
              <span className="text-zinc-500"> · Paid Tier ended {formatDate(me.paidTierEndedAt)}</span>
            )}
          </dd>
        </dl>

        {me.tier === "Free" && <PaidTierRequest requestedAt={me.paidTierRequestedAt ?? null} />}

        <DataExportPanel latest={latestExport} />
        <DeleteAccountPanel alias={me.alias} />
      </div>
    </div>
  )
}
