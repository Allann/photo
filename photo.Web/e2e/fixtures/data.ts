import type { ExifData, Gallery, Group, Post, TaxonomyNode } from "../../lib/types"

const exif: ExifData = {
  shutterSpeed: "1/250",
  aperture: "5.6",
  iso: 400,
  focalLength: "400",
  make: "Canon",
  model: "EOS R5",
  dateShot: "2026-05-01T06:30:00Z",
}

export const taxonomy: TaxonomyNode[] = [
  {
    id: "n-aus",
    name: "Australia",
    slug: "australia",
    path: "/australia",
    parentId: null,
    children: [
      { id: "n-qld", name: "Queensland", slug: "queensland", path: "/australia/queensland", parentId: "n-aus", children: [] },
    ],
  },
  { id: "n-birds", name: "Birds", slug: "birds", path: "/birds", parentId: null, children: [] },
]

export const seqBirds: Group = {
  id: "g-seq-birds",
  name: "SEQ Bird Watchers",
  status: "Active",
  memberCount: 18,
  taxonomyPath: "Queensland · Birds",
  taxonomyNodeIds: ["n-qld", "n-birds"],
  isMember: false,
}

export const qldMacro: Group = {
  id: "g-qld-macro",
  name: "Queensland Macro Society",
  status: "Dormant",
  memberCount: 9,
  taxonomyPath: "Queensland",
  taxonomyNodeIds: ["n-qld"],
  isMember: false,
}

const post = (id: string, blob: string, alias: string, context: string | null): Post => ({
  id,
  memberId: `m-${alias}`,
  memberAlias: alias,
  groupId: seqBirds.id,
  groupName: seqBirds.name,
  workId: `w-${id}`,
  versionId: `v-${id}`,
  versionNumber: 1,
  masterId: `${blob}-master.jpg`,
  thumbnailId: `${blob}-thumb.jpg`,
  shootingContext: context,
  versionNote: null,
  critiqueRequested: true,
  ownerApproved: true,
  pinned: false,
  appreciationCount: 0,
  appreciatedByViewer: false,
  critiqueCount: 0,
  exif,
  postedAt: "2026-06-01T10:00:00Z",
})

export const seqBirdsPosts: Post[] = [
  post("p1", "dawn", "shutterbug", "Fog lifting over the lagoon"),
  post("p2", "reef", "tidewatcher", null),
  post("p3", "forest", "canopyclimber", "Handheld under the canopy"),
]

export const shutterbugGallery: Gallery = {
  memberId: "m-shutterbug",
  alias: "shutterbug",
  exhibitedCount: 3,
  page: 1,
  pageSize: 100,
  works: [
    { workId: "w1", position: 1, versionId: "v1", versionNumber: 1, thumbnailId: "dawn-thumb.jpg", imageId: "dawn-thumb.jpg", exif, shootingContext: "Fog lifting over the lagoon at 6am", exhibitedAt: "2026-06-01T10:00:00Z" },
    { workId: "w2", position: 2, versionId: "v2", versionNumber: 2, thumbnailId: "reef-thumb.jpg", imageId: "reef-thumb.jpg", exif: { ...exif, iso: 100 }, shootingContext: null, exhibitedAt: "2026-06-02T10:00:00Z" },
    { workId: "w3", position: 3, versionId: "v3", versionNumber: 1, thumbnailId: "forest-thumb.jpg", imageId: "forest-thumb.jpg", exif, shootingContext: "Handheld under the canopy", exhibitedAt: "2026-06-03T10:00:00Z" },
  ],
}
