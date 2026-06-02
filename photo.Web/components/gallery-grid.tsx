import { PhotoCard } from "./photo-card"
import { Skeleton } from "@/components/ui/skeleton"
import type { Post } from "@/lib/types"

interface Props {
  posts: Post[]
  getImageSrc: (post: Post) => string
  onAppreciate?: (postId: string) => void
  onPhotoClick?: (post: Post) => void
  isLoading?: boolean
  emptyMessage?: string
}

export function GalleryGrid({
  posts,
  getImageSrc,
  onAppreciate,
  onPhotoClick,
  isLoading = false,
  emptyMessage = "No photos yet.",
}: Props) {
  if (isLoading) {
    return (
      <div className="columns-1 sm:columns-2 lg:columns-3 gap-3 space-y-3">
        {Array.from({ length: 6 }).map((_, i) => (
          <div key={i} className="break-inside-avoid">
            <Skeleton className="w-full h-48 bg-zinc-900" />
          </div>
        ))}
      </div>
    )
  }

  if (posts.length === 0) {
    return (
      <div className="flex items-center justify-center py-24">
        <p className="text-sm text-zinc-500">{emptyMessage}</p>
      </div>
    )
  }

  return (
    <div className="columns-1 sm:columns-2 lg:columns-3 gap-3 space-y-3">
      {posts.map(post => (
        <div key={post.id} className="break-inside-avoid">
          <PhotoCard
            post={post}
            imageSrc={getImageSrc(post)}
            onAppreciate={onAppreciate ? () => onAppreciate(post.id) : undefined}
            onPhotoClick={onPhotoClick ? () => onPhotoClick(post) : undefined}
          />
        </div>
      ))}
    </div>
  )
}
