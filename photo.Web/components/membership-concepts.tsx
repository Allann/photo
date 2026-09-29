"use client"

import Image from "next/image"
import Link from "next/link"
import { Check, Download, Monitor } from "lucide-react"
import { useState } from "react"

type Concept = "gallery" | "editorial" | "photoview"

const concepts: Record<Concept, { eyebrow: string; title: string; deck: string; approach: string }> = {
  gallery: {
    eyebrow: "Concept one · Living gallery",
    title: "A membership shaped by what people are making now.",
    deck: "Talovyn brings remarkable Australian photography into view, then gives every member a better home for their own work.",
    approach: "A dark, image-led proposition where public work acts as the constantly changing proof of the community.",
  },
  editorial: {
    eyebrow: "Concept two · The considered portfolio",
    title: "Give the work the room it has earned.",
    deck: "A quieter membership page for photographers who value a deliberate public body of work, insightful feedback, and a place to return to.",
    approach: "A typographic, editorial direction: premium without looking like a generic software pricing page.",
  },
  photoview: {
    eyebrow: "Concept three · PhotoView first",
    title: "Your best place to look at photographs is on your own desktop.",
    deck: "PhotoView is Talovyn’s free desktop companion. Every membership begins with a better way to view, organise, and present the work you care about.",
    approach: "The desktop app is the hero; community membership expands outward from a valuable free product.",
  },
}

const members = [
  { src: "/poc-images/dawn.jpg", title: "Daybreak, Glass House Mountains", name: "Amelia Rowe", place: "Queensland" },
  { src: "/poc-images/forest.jpg", title: "After Rain", name: "Noah Kim", place: "Victoria" },
  { src: "/poc-images/reef.jpg", title: "Low Tide", name: "Mia Chen", place: "Western Australia" },
]

function Brand() {
  return <Link href="/" className="text-xs font-semibold tracking-[0.28em] text-amber-400">TALOVYN</Link>
}

function Navigation({ active }: { active: Concept }) {
  return <header className="mx-auto flex max-w-7xl items-center justify-between px-5 py-6 sm:px-8">
    <Brand />
    <nav aria-label="Concept navigation" className="hidden items-center gap-6 text-xs text-zinc-500 md:flex">
      {(Object.keys(concepts) as Concept[]).map((concept) => <Link key={concept} href={`/membership/${concept}`} className={active === concept ? "text-amber-400" : "hover:text-zinc-200"}>{concepts[concept].eyebrow.split("· ")[1]}</Link>)}
    </nav>
    <button className="rounded-sm border border-amber-400/60 px-3 py-2 text-xs font-medium text-amber-300">Join Talovyn</button>
  </header>
}

function TierCards() {
  const [yearly, setYearly] = useState(true)
  const plans = [
    { name: "Free", price: "0", note: "A generous place to begin", features: ["PhotoView desktop app", "Public gallery", "Core collections"] },
    { name: "Studio", price: yearly ? "9" : "12", note: "For an active practice", features: ["Everything in Free", "Private collections", "Portfolio insights", "Priority discovery"] },
    { name: "Archive", price: yearly ? "18" : "24", note: "For the work you are building", features: ["Everything in Studio", "Custom portfolio", "Advanced insights", "Concierge support"] },
  ]
  return <section className="mx-auto max-w-7xl px-5 py-24 sm:px-8" id="membership">
    <div className="mb-10 flex flex-wrap items-end justify-between gap-5"><div><p className="text-xs tracking-[0.2em] text-amber-400 uppercase">Choose your rhythm</p><h2 className="mt-3 text-3xl font-medium tracking-tight text-zinc-100">Start free. Stay for the work.</h2></div><div className="rounded-full border border-zinc-700 p-1 text-xs"><button onClick={() => setYearly(true)} className={`rounded-full px-3 py-1.5 ${yearly ? "bg-amber-400 text-zinc-950" : "text-zinc-400"}`}>Yearly <span className="text-[10px]">save 25%</span></button><button onClick={() => setYearly(false)} className={`rounded-full px-3 py-1.5 ${!yearly ? "bg-amber-400 text-zinc-950" : "text-zinc-400"}`}>Monthly</button></div></div>
    <div className="grid gap-px overflow-hidden border border-zinc-800 bg-zinc-800 md:grid-cols-3">
      {plans.map((plan, index) => <article key={plan.name} className={`relative bg-zinc-950 p-7 ${index === 1 ? "bg-zinc-900" : ""}`}>
        {index === 1 && <span className="absolute right-5 top-5 bg-amber-400 px-2 py-1 text-[10px] font-bold uppercase tracking-wide text-zinc-950">Most chosen</span>}
        <p className="text-sm text-amber-400">{plan.name}</p><p className="mt-5 text-4xl font-medium text-zinc-100">${plan.price}<span className="text-sm text-zinc-500"> / month</span></p><p className="mt-2 min-h-10 text-sm text-zinc-400">{plan.note}</p>
        <button className={`mt-7 w-full py-3 text-sm font-medium ${index === 1 ? "bg-amber-400 text-zinc-950" : "border border-zinc-600 text-zinc-100"}`}>{index === 0 ? "Download PhotoView" : `Choose ${plan.name}`}</button>
        <ul className="mt-7 space-y-3 text-sm text-zinc-300">{plan.features.map((feature) => <li className="flex gap-2" key={feature}><Check className="mt-0.5 size-4 shrink-0 text-amber-400" />{feature}</li>)}</ul>
      </article>)}
    </div>
    <p className="mt-5 text-xs text-zinc-500">All plans include PhotoView for desktop. Cancel paid memberships any time; your public work remains yours.</p>
  </section>
}

function PhotoViewPanel() {
  return <section className="mx-auto max-w-7xl px-5 py-20 sm:px-8"><div className="grid overflow-hidden border border-amber-400/25 bg-zinc-900 lg:grid-cols-[1fr_1.3fr]"><div className="p-8 sm:p-12"><div className="flex items-center gap-2 text-amber-400"><Monitor className="size-5" /><span className="text-xs font-medium tracking-[0.18em] uppercase">Talovyn PhotoView</span></div><h2 className="mt-8 text-3xl font-medium leading-tight text-zinc-100">The desktop app is free. The attention it gives your photographs is not an afterthought.</h2><p className="mt-5 max-w-md text-base leading-7 text-zinc-400">View full resolution work, arrange collections, and make a quiet presentation without a browser full of distractions.</p><button className="mt-8 inline-flex items-center gap-2 bg-amber-400 px-4 py-3 text-sm font-medium text-zinc-950"><Download className="size-4" />Download for desktop</button><p className="mt-3 text-xs text-zinc-500">Available with a free Talovyn account · Windows and macOS</p></div><div className="relative min-h-[330px] overflow-hidden border-t border-zinc-800 bg-zinc-950 lg:border-l lg:border-t-0"><div className="absolute inset-x-7 top-8 rounded-t-md border border-zinc-700 bg-zinc-900 shadow-2xl"><div className="flex h-9 items-center gap-2 border-b border-zinc-700 px-3"><span className="size-2 rounded-full bg-amber-400" /><span className="size-2 rounded-full bg-zinc-600" /><span className="text-[10px] text-zinc-500">PhotoView · Queensland</span></div><div className="grid grid-cols-[62px_1fr] p-3"><div className="border-r border-zinc-800 text-[10px] leading-7 text-zinc-500">Library<br/>Favourites<br/><span className="text-amber-400">Collections</span><br/>Shared</div><div className="grid grid-cols-3 gap-2 pl-3">{members.map((member) => <div className="relative aspect-[3/4]" key={member.src}><Image src={member.src} alt="" fill className="object-cover" /></div>)}</div></div></div></div></div></section>
}

export function MembershipConcept({ concept }: { concept: Concept }) {
  const content = concepts[concept]
  const heroImage = members[concept === "gallery" ? 0 : concept === "editorial" ? 1 : 2]
  return <main className={concept === "editorial" ? "min-h-screen bg-[#11110f]" : "min-h-screen bg-zinc-950"}>
    <Navigation active={concept} />
    <section className={`mx-auto max-w-7xl px-5 pb-20 pt-12 sm:px-8 sm:pt-20 ${concept === "editorial" ? "lg:grid lg:grid-cols-[1.1fr_0.9fr] lg:gap-16" : ""}`}>
      <div className={concept === "photoview" ? "max-w-3xl" : ""}><p className="text-xs tracking-[0.22em] text-amber-400 uppercase">{content.eyebrow}</p><h1 className="mt-5 max-w-4xl text-5xl font-medium leading-[0.98] tracking-[-0.045em] text-zinc-100 sm:text-7xl">{content.title}</h1><p className="mt-7 max-w-xl text-lg leading-8 text-zinc-400">{content.deck}</p><div className="mt-9 flex flex-wrap gap-3"><a href="#membership" className="bg-amber-400 px-5 py-3 text-sm font-medium text-zinc-950">Explore membership</a><button className="border border-zinc-700 px-5 py-3 text-sm text-zinc-200">Download PhotoView</button></div><p className="mt-7 max-w-lg text-xs leading-5 text-zinc-500">{content.approach}</p></div>
      {concept !== "photoview" && <figure className="relative mt-12 min-h-[360px] overflow-hidden border border-zinc-800 lg:mt-0"><Image src={heroImage.src} alt={heroImage.title} fill priority className="object-cover" /><figcaption className="absolute inset-x-0 bottom-0 bg-gradient-to-t from-zinc-950/90 to-transparent px-5 pb-5 pt-16"><p className="text-sm text-zinc-100">{heroImage.title}</p><p className="mt-1 text-xs text-zinc-300">{heroImage.name} · {heroImage.place}</p></figcaption></figure>}
      {concept === "photoview" && <div className="mt-16 grid grid-cols-3 gap-3">{members.map((member) => <figure key={member.src} className="relative aspect-[3/4] overflow-hidden border border-zinc-800"><Image src={member.src} alt={member.title} fill className="object-cover" /></figure>)}</div>}
    </section>
    {concept === "gallery" && <section className="border-y border-zinc-800 bg-zinc-900/40"><div className="mx-auto max-w-7xl px-5 py-9 sm:px-8"><div className="flex flex-wrap items-baseline justify-between gap-4"><p className="text-sm text-zinc-200">From Talovyn today <span className="ml-2 text-xs text-zinc-500">Public work, selected by its makers</span></p><button className="text-xs text-amber-400">See the living gallery</button></div></div></section>}
    {concept === "editorial" && <section className="mx-auto max-w-7xl px-5 pb-8 sm:px-8"><blockquote className="max-w-3xl border-l-2 border-amber-400 pl-6 text-2xl leading-9 text-zinc-300">“A membership shouldn’t make a portfolio louder. It should make the work easier to spend time with.”</blockquote></section>}
    <PhotoViewPanel />
    <TierCards />
    <footer className="border-t border-zinc-800 px-5 py-8 text-center text-xs text-zinc-600">Talovyn · photography with room to breathe</footer>
  </main>
}
