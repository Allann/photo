import type { Metadata } from "next"
import { MembershipLanding } from "@/components/membership-landing"

export const metadata: Metadata = {
  title: "Membership | Talovyn",
  description: "A considered home for Australian photographers and their work.",
}

export default function MembershipPage() {
  return <MembershipLanding />
}
