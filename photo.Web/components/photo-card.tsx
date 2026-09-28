"use client"
import Image from "next/image"
import Link from "next/link"
import { Heart } from "lucide-react"
import { ExifDisplay } from "./exif-display"
import type { Post } from "@/lib/types"

interface Props {
  post: Post
  imageSrc: string
  onAppreciate?: () => void
  onPhotoClick?: () => void
}

export function PhotoCard({ post, imageSrc, onAppreciate, onPhotoClick }: Props) {
  return (
    <div className="group relative bg-zinc-900 overflow-hidden">
      <Link
        href={`/post/${post.id}`}
        className="relative block overflow-hidden cursor-pointer"
        style={{ aspectRatio: "4/3" }}
        onClick={onPhotoClick ? e => { e.preventDefault(); onPhotoClick() } : undefined}
      >
        <Image
          src={imageSrc}
          alt={`Photo by ${post.memberAlias}`}
          fill
          className="object-cover"
          sizes="(max-width: 768px) 100vw, (max-width: 1200px) 50vw, 33vw"
          unoptimized
        />
        {post.exif && (
          <div className="absolute inset-0 bg-black/70 opacity-0 group-hover:opacity-100 transition-opacity flex items-end p-3">
            <ExifDisplay exif={post.exif} />
          </div>
        )}
      </Link>
      <div className="px-3 py-2 flex items-center justify-between">
        {post.pinned && (
          <span className="text-[10px] uppercase tracking-wider text-amber-500 mr-2" aria-label="Pinned">Pinned</span>
        )}
        <Link
          href={`/gallery/${post.memberId}`}
          className="text-xs text-zinc-400 hover:text-zinc-100 transition-colors"
        >
          {post.memberAlias}
        </Link>
        {onAppreciate ? (
          <button
            onClick={onAppreciate}
            aria-label="Appreciate"
            className="flex items-center gap-1.5 text-zinc-500 hover:text-amber-500 transition-colors"
          >
            <Heart className="w-3.5 h-3.5" />
            <span className="text-xs">{post.appreciationCount}</span>
          </button>
        ) : (
          <span
            aria-label={`${post.appreciationCount} Appreciation`}
            className={`flex items-center gap-1.5 ${post.appreciatedByViewer ? "text-amber-500" : "text-zinc-500"}`}
          >
            <Heart className="w-3.5 h-3.5" fill={post.appreciatedByViewer ? "currentColor" : "none"} />
            <span className="text-xs">{post.appreciationCount}</span>
          </span>
        )}
      </div>
    </div>
  )
}
