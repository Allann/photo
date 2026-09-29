import { notFound } from "next/navigation"
import { MembershipConcept } from "@/components/membership-concepts"

const concepts = ["gallery", "editorial", "photoview"] as const

export function generateStaticParams() {
  return concepts.map((concept) => ({ concept }))
}

export default async function MembershipConceptPage({ params }: { params: Promise<{ concept: string }> }) {
  const { concept } = await params
  if (!concepts.includes(concept as (typeof concepts)[number])) notFound()
  return <MembershipConcept concept={concept as (typeof concepts)[number]} />
}
