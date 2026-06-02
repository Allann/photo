import { AuthHeader } from "@/components/layout/auth-header"

export default function DashboardLayout({
  children,
}: {
  children: React.ReactNode
}) {
  return (
    <div className="min-h-screen bg-zinc-950">
      <AuthHeader />
      {children}
    </div>
  )
}
