export interface MemberProfile {
  id: string
  email: string
  alias: string
  editingSoftwarePreference: string | null
  tier: "Free" | "Paid"
  paidTierSince: string | null
  paidTierEndedAt: string | null
}

export interface TaxonomyNode {
  id: string
  name: string
  slug: string
  path: string
  parentId: string | null
  children: TaxonomyNode[]
}

export interface Group {
  id: string
  slug: string
  name: string
  status: "Active" | "Dormant" | "Archived"
  memberCount: number
  taxonomyPath: string
}

export interface ExifData {
  shutterSpeed: string | null
  aperture: string | null
  iso: number | null
  focalLength: string | null
  make: string | null
  model: string | null
  dateShot: string | null
}

export interface Post {
  id: string
  memberId: string
  memberAlias: string
  groupSlug: string
  masterId: string
  thumbnailId: string
  shootingContext: string | null
  critiqueRequested: boolean
  ownerApproved: boolean
  appreciationCount: number
  exif: ExifData | null
  postedAt: string
}

export interface GalleryPost extends Post {
  groupName: string
}
