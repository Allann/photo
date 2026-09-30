export interface MemberProfile {
  id: string
  email: string
  alias: string
  editingSoftwarePreference: string | null
  tier: "Free" | "Paid"
  paidTierSince: string | null
  paidTierEndedAt: string | null
  /** Null means unlimited (Paid Tier). */
  exhibitLimit: number | null
  /** Free Tier: when the Member asked the Site Admin for the Paid Tier, while that request is open. */
  paidTierRequestedAt?: string | null
}

export interface SiteAdmin {
  id: string
  alias: string
  email: string
}

/** A Member as the Site Admin sees them when managing the Paid Tier. */
export interface AdminMember {
  id: string
  alias: string
  email: string
  tier: "Free" | "Paid"
  paidTierSince: string | null
  paidTierRequestedAt: string | null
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
  /** On a single Group's response: the caller is its Group Admin or the Site Admin. */
  canModerate?: boolean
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
  /** What changed from the previous Version, if the owner said. */
  note: string | null
  createdAt: string
}

/** A Work as its owner sees it in the Studio. */
export interface Work {
  id: string
  ownerId: string
  shootingContext: string | null
  exhibited: boolean
  galleryPosition: number | null
  postCount: number
  currentVersion: Version
  versions: Version[]
  /** Version numbers are never reused, so this can skip a deleted Version's number. */
  nextVersionNumber: number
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
  versionNote: string | null
  critiqueRequested: boolean
  ownerApproved: boolean
  /** Pinned to the top of its Group by a Group Admin. */
  pinned: boolean
  appreciationCount: number
  appreciatedByViewer: boolean
  critiqueCount: number
  exif: ExifData | null
  postedAt: string
}

/** An Exhibited Work at its current Version. imageId is the Master for signed-in Members, the Thumbnail for guests. */
export interface GalleryWork {
  workId: string
  position: number
  versionId: string
  versionNumber: number
  thumbnailId: string
  imageId: string
  exif: ExifData
  shootingContext: string | null
  exhibitedAt: string
}

export interface Gallery {
  memberId: string
  alias: string
  exhibitedCount: number
  page: number
  pageSize: number
  works: GalleryWork[]
}

/** A public, recent Work from a Member Gallery for Talovyn's community-facing surfaces. */
export interface CommunityGalleryWork {
  memberId: string
  memberAlias: string
  workId: string
  thumbnailId: string
  exhibitedAt: string
}

export interface CommunityGallery {
  works: CommunityGalleryWork[]
}

/** A Series as its owner manages it in the Studio (Paid Tier). */
export interface Series {
  id: string
  name: string
  description: string | null
  position: number
  workIds: string[]
}

/** A Series in the Member Gallery, with its Works in the chosen order. */
export interface GallerySeries {
  id: string
  name: string
  description: string | null
  works: GalleryWork[]
}

export type CriterionType = "technical" | "subjective"

/** One dimension a Critique is scored on, 0–10. */
export interface CritiqueCriterion {
  code: string
  label: string
  type: CriterionType
  sortOrder: number
}

export interface CritiqueScore {
  criterion: string
  label: string
  type: CriterionType
  score: number
}

export interface Critique {
  id: string
  postId: string
  criticId: string
  criticAlias: string
  text: string | null
  scores: CritiqueScore[]
  submittedAt: string
}

export interface CritiqueAggregate {
  postId: string
  critiqueCount: number
  criteria: { criterion: string; label: string; type: CriterionType; mean: number; count: number }[]
}

/** One Post in a Work's Follow-up thread within a Group, as the viewer may see it. */
export interface FollowUpEntry {
  postId: string | null
  versionNumber: number
  postedAt: string | null
  /** The owner deleted this Post or its Version. */
  removed: boolean
  canOpen: boolean
  critiquedByViewer: boolean
  thumbnailId: string | null
  masterId: string | null
  versionNote: string | null
  critiqueCount: number | null
  /** Mean Critique score per criterion; null when the viewer cannot open this Post. */
  scores: CritiqueAggregate["criteria"] | null
}

/** A Work's Posts in one Group, oldest Version first. */
export interface FollowUpThread {
  latestPostId: string
  /** The owner and Paid Tier Members can open every Post and see the progression. */
  seesProgression: boolean
  posts: FollowUpEntry[]
}

/** Sent with 403 when a Member opens an earlier Post of a Follow-up without the Paid Tier. */
export interface PaidTierRequired {
  latestPostId: string
  message: string
}

/** What deleting a Version or Work takes with it, shown before the owner confirms. */
export interface DeletionCost {
  versions: number
  posts: number
  critiques: number
  appreciations: number
  groups: { groupId: string; groupName: string; posts: number; critiques: number }[]
  /** Deleting a Work's only Version deletes the Work. */
  deletesWork: boolean
}

/** Where the Member's gallery stands after a Paid Tier lapse. */
export interface LapseStatus {
  /** "grace": the 30 days after the Paid Tier ended; "lapsed": after them, on the Free Tier. */
  state: "none" | "grace" | "lapsed"
  graceEndsAt: string | null
  keptWorkIds: string[]
  suspendedWorkCount: number
  /** On the Paid Tier again, with Works a lapse took out. */
  canRestore: boolean
  keepLimit: number
}

/** A Member's report that a Post or Critique is inappropriate, as moderators see it. */
export interface Report {
  id: string
  groupId: string
  target: "post" | "critique"
  postId: string
  critiqueId: string | null
  reporterId: string
  reporterAlias: string
  reason: string
  reportedAt: string
  open: boolean
  resolvedAt: string | null
  resolutionNote: string | null
}

/** A page of a taxonomy node's rolled-up feed, newest first. */
export interface TaxonomyFeed {
  slug: string
  name: string
  total: number
  page: number
  pageSize: number
  posts: Post[]
}

/** A formal Event in a Group's calendar, created by a Group Admin. */
export interface GroupEvent {
  id: string
  groupId: string
  location: string
  startsAt: string
  description: string
  cancelled: boolean
  attendingCount: number
  /** The caller's RSVP, if any. */
  myRsvp: "attending" | "not_attending" | null
}

/** The Group Admin's view of an Event's RSVPs. */
export interface RsvpList {
  eventId: string
  headcount: number
  rsvps: { memberId: string; alias: string; answer: "attending" | "not_attending"; respondedAt: string }[]
}

/** An informal, Member-made invitation to shoot somewhere on a day. Not an Event. */
export interface ShootInvite {
  inviteId: string
  groupId: string
  where: string
  /** yyyy-MM-dd */
  on: string
  note: string | null
  hostId: string
  hostAlias: string
  /** Aliases of the Members coming. */
  coming: string[]
  /** The caller's answer, if any. */
  amComing: boolean | null
}

/** Where the Member's latest data export stands. */
export interface DataExportStatus {
  id: string
  status: "pending" | "ready"
  requestedAt: string
  readyAt: string | null
  downloadUrl: string | null
}

/** A Group as the Site Admin oversees it. */
export interface AdminGroup {
  id: string
  name: string
  status: Group["status"]
  memberCount: number
  memberThreshold: number
  belowThresholdSince: string | null
  dormantSince: string | null
  admins: { memberId: string; alias: string; appointedAt: string }[]
  hasGroupAdmin: boolean
  taxonomyNodeIds: string[]
}

export interface GroupMember {
  id: string
  alias: string
  joinedAt: string
}

/** A Group Admin's request to move a taxonomy node under a different parent. */
export interface ReparentProposal {
  id: string
  nodeId: string
  currentParentId: string | null
  proposedParentId: string
  reason: string | null
  proposedBy: string
  proposedAt: string
  status: string
}
