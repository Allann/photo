"use client"
// PROTOTYPE — floating variant switcher for throwaway UI prototypes. Never rendered in production.
import { useCallback, useEffect } from "react"
import { usePathname, useRouter, useSearchParams } from "next/navigation"

interface Props {
  variants: { key: string; name: string }[]
  current: string
}

export function PrototypeSwitcher({ variants, current }: Props) {
  const router = useRouter()
  const pathname = usePathname()
  const searchParams = useSearchParams()
  const index = Math.max(0, variants.findIndex(v => v.key === current))

  const go = useCallback(
    (delta: number) => {
      const next = variants[(index + delta + variants.length) % variants.length]
      const params = new URLSearchParams(searchParams.toString())
      params.set("variant", next.key)
      router.replace(`${pathname}?${params.toString()}`, { scroll: false })
    },
    [index, variants, searchParams, pathname, router],
  )

  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      const el = e.target as HTMLElement | null
      if (el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.isContentEditable)) return
      if (e.key === "ArrowLeft") go(-1)
      if (e.key === "ArrowRight") go(1)
    }
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  }, [go])

  if (process.env.NODE_ENV === "production") return null

  const v = variants[index]
  return (
    <div className="fixed bottom-4 left-1/2 -translate-x-1/2 z-[100] flex items-center gap-3 rounded-full bg-white text-black px-4 py-2 shadow-2xl text-sm font-medium">
      <button type="button" onClick={() => go(-1)} aria-label="Previous variant" className="px-1">
        ←
      </button>
      <span>
        {v.key} — {v.name}
      </span>
      <button type="button" onClick={() => go(1)} aria-label="Next variant" className="px-1">
        →
      </button>
    </div>
  )
}
