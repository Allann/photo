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
  name: string
  status: "Active" | "Dormant" | "Archived"
  memberCount: number
  taxonomyPath: string
  taxonomyNodeIds: string[]
  isMember: boolean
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

export interface Version {
  id: string
  number: number
  masterId: string
  thumbnailId: string
  exif: ExifData
  createdAt: string
}

/** A Work as its owner sees it in the Studio. */
export interface Work {
  id: string
  ownerId: string
  shootingContext: string | null
  exhibited: boolean
  postCount: number
  currentVersion: Version
  versions: Version[]
  createdAt: string
}

export interface Post {
  id: string
  memberId: string
  memberAlias: string
  groupId: string
  groupName: string
  workId: string
  versionId: string
  versionNumber: number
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
