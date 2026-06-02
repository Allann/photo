import { PublicHeader } from "@/components/layout/public-header"
import { TaxonomyBrowserContent } from "@/components/taxonomy-browser-content"

export default function TaxonomyBrowserPage() {
  return (
    <div className="min-h-screen bg-zinc-950">
      <PublicHeader />
      <TaxonomyBrowserContent />
    </div>
  )
}
