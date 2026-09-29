"use client"

import Image from "next/image"
import Link from "next/link"
import { Check, Download, Monitor } from "lucide-react"
import { useCommunityGallery } from "@/lib/api/gallery"

const works = [
  { src: "/poc-images/dawn.jpg", title: "Daybreak, Glass House Mountains", byline: "Amelia Rowe · Queensland", memberId: undefined },
  { src: "/poc-images/forest.jpg", title: "After Rain", byline: "Noah Kim · Victoria", memberId: undefined },
  { src: "/poc-images/reef.jpg", title: "Low Tide", byline: "Mia Chen · Western Australia", memberId: undefined },
]

function Header() {
  return <header className="mx-auto flex max-w-7xl items-center justify-between px-5 py-6 sm:px-8">
    <Link href="/" className="text-xs font-semibold tracking-[0.28em] text-amber-400">TALOVYN</Link>
    <nav className="hidden items-center gap-6 text-xs text-zinc-500 md:flex" aria-label="Main navigation">
      <Link href="/" className="hover:text-zinc-200">Explore</Link>
      <a href="#photoview" className="hover:text-zinc-200">PhotoView</a>
      <a href="#membership" className="text-amber-400">Membership</a>
    </nav>
    <Link href="/signin?callbackUrl=%2Fmembership" className="border border-amber-400/60 px-3 py-2 text-xs font-medium text-amber-300">Join Talovyn</Link>
  </header>
}

export function MembershipLanding() {
  const { data: communityGallery } = useCommunityGallery(3)
  const communityWorks = communityGallery?.works ?? []
  const displayWorks = communityWorks.length > 0
    ? communityWorks.map(work => ({ src: `/img/${work.thumbnailId}`, title: "From the Talovyn community", byline: work.memberAlias, memberId: work.memberId }))
    : works
  const heroWork = displayWorks[1] ?? displayWorks[0]
  return <main className="min-h-screen bg-[#11110f] text-zinc-100">
    <Header />
    <section className="mx-auto grid max-w-7xl gap-12 px-5 pb-20 pt-12 sm:px-8 sm:pt-20 lg:grid-cols-[1.1fr_0.9fr] lg:gap-16">
      <div><p className="text-xs tracking-[0.22em] text-amber-400 uppercase">Talovyn membership</p><h1 className="mt-5 max-w-4xl text-5xl font-medium leading-[0.98] tracking-[-0.045em] sm:text-7xl">Give the work the room it has earned.</h1><p className="mt-7 max-w-xl text-lg leading-8 text-zinc-400">Talovyn is a considered home for Australian photographers. Start with PhotoView on desktop, then choose how much room your practice needs.</p><div className="mt-9 flex flex-wrap gap-3"><a href="#membership" className="bg-amber-400 px-5 py-3 text-sm font-medium text-zinc-950">Explore membership</a><a href="#photoview" className="border border-zinc-700 px-5 py-3 text-sm text-zinc-200">Get PhotoView</a></div></div>
      <figure className="relative min-h-[360px] overflow-hidden border border-zinc-800"><Image src={heroWork.src} alt={heroWork.title} fill priority className="object-cover" sizes="(max-width: 1024px) 100vw, 42vw" unoptimized={communityWorks.length > 0} /><figcaption className="absolute inset-x-0 bottom-0 bg-gradient-to-t from-zinc-950/90 to-transparent px-5 pb-5 pt-16"><p className="text-sm">{heroWork.title}</p>{heroWork.memberId ? <Link href={`/gallery/${heroWork.memberId}`} className="mt-1 block text-xs text-zinc-300 hover:text-amber-300">{heroWork.byline}</Link> : <p className="mt-1 text-xs text-zinc-300">{heroWork.byline}</p>}</figcaption></figure>
    </section>

    <section className="mx-auto max-w-7xl px-5 pb-8 sm:px-8"><blockquote className="max-w-3xl border-l-2 border-amber-400 pl-6 text-2xl leading-9 text-zinc-300">“A membership shouldn’t make a portfolio louder. It should make the work easier to spend time with.”</blockquote></section>

    <section id="photoview" className="mx-auto max-w-7xl px-5 py-20 sm:px-8"><div className="grid overflow-hidden border border-amber-400/25 bg-zinc-900 lg:grid-cols-[1fr_1.3fr]"><div className="p-8 sm:p-12"><div className="flex items-center gap-2 text-amber-400"><Monitor className="size-5" /><span className="text-xs font-medium tracking-[0.18em] uppercase">Talovyn PhotoView</span></div><h2 className="mt-8 text-3xl font-medium leading-tight">The desktop app is free. The attention it gives your photographs is not an afterthought.</h2><p className="mt-5 max-w-md text-base leading-7 text-zinc-400">View full-resolution work, arrange collections, and make a quiet presentation without a browser full of distractions.</p><Link href="/signin?callbackUrl=%2Fmembership" className="mt-8 inline-flex items-center gap-2 bg-amber-400 px-4 py-3 text-sm font-medium text-zinc-950"><Download className="size-4" />Get PhotoView</Link><p className="mt-3 text-xs text-zinc-500">Included with a free Talovyn account · Windows and macOS</p></div><div className="relative min-h-[330px] overflow-hidden border-t border-zinc-800 bg-zinc-950 lg:border-l lg:border-t-0"><div className="absolute inset-x-7 top-8 rounded-t-md border border-zinc-700 bg-zinc-900 shadow-2xl"><div className="flex h-9 items-center gap-2 border-b border-zinc-700 px-3"><span className="size-2 rounded-full bg-amber-400" /><span className="size-2 rounded-full bg-zinc-600" /><span className="text-[10px] text-zinc-500">PhotoView · community work</span></div><div className="grid grid-cols-[62px_1fr] p-3"><div className="border-r border-zinc-800 text-[10px] leading-7 text-zinc-500">Library<br/>Favourites<br/><span className="text-amber-400">Collections</span><br/>Shared</div><div className="grid grid-cols-3 gap-2 pl-3">{displayWorks.map((work) => <div className="relative aspect-[3/4]" key={work.src}><Image src={work.src} alt="" fill className="object-cover" sizes="160px" unoptimized={communityWorks.length > 0} /></div>)}</div></div></div></div></div></section>

    <section id="membership" className="mx-auto max-w-7xl px-5 py-24 sm:px-8"><p className="text-xs tracking-[0.2em] text-amber-400 uppercase">Membership</p><h2 className="mt-3 text-3xl font-medium tracking-tight">Start free. Stay for the work.</h2><div className="mt-10 grid gap-px overflow-hidden border border-zinc-800 bg-zinc-800 md:grid-cols-2"><article className="bg-zinc-950 p-7"><p className="text-sm text-amber-400">Free</p><p className="mt-5 text-4xl font-medium">Free</p><p className="mt-2 min-h-10 text-sm text-zinc-400">A real home for your work.</p><Link href="/signin?callbackUrl=%2Fmembership" className="mt-7 block w-full border border-zinc-600 py-3 text-center text-sm font-medium">Join free</Link><ul className="mt-7 space-y-3 text-sm text-zinc-300"><li className="flex gap-2"><Check className="size-4 text-amber-400" />PhotoView desktop app</li><li className="flex gap-2"><Check className="size-4 text-amber-400" />Public gallery</li><li className="flex gap-2"><Check className="size-4 text-amber-400" />Core collections</li></ul></article><article className="bg-zinc-900 p-7"><p className="text-sm text-amber-400">Paid membership</p><p className="mt-5 text-4xl font-medium">Coming soon</p><p className="mt-2 min-h-10 text-sm text-zinc-400">More room for the work in progress.</p><Link href="/signin?callbackUrl=%2Fmembership" className="mt-7 block w-full bg-amber-400 py-3 text-center text-sm font-medium text-zinc-950">Join the waitlist</Link><ul className="mt-7 space-y-3 text-sm text-zinc-300"><li className="flex gap-2"><Check className="size-4 text-amber-400" />Everything in Free</li><li className="flex gap-2"><Check className="size-4 text-amber-400" />Full progression history</li><li className="flex gap-2"><Check className="size-4 text-amber-400" />Expanded gallery control</li></ul></article></div><p className="mt-5 text-xs text-zinc-500">All plans include PhotoView. Your public work remains yours.</p></section>
    <footer className="border-t border-zinc-800 px-5 py-8 text-center text-xs text-zinc-600">Talovyn · photography with room to breathe</footer>
  </main>
}
