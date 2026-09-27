// PROTOTYPE — throwaway stub data for the Follow-up UI prototype. Not wired to the API.
// One Work ("Kookaburra at dawn") with three Versions, each Posted to the same Group.
// Post 1 is the original; Posts 2 and 3 are Follow-ups.

export interface StubScores {
  exposure: number
  focus: number
  composition: number
  light: number
}

export interface StubPost {
  id: string
  versionNumber: number
  versionNote: string | null
  postedAt: string
  critiqueRequested: boolean
  critiqueCount: number
  appreciationCount: number
  scores: StubScores | null
  // How the stub photo is rendered, to fake the visible difference between Versions.
  look: { brightness: number; zoom: number }
}

export const work = {
  title: "Kookaburra at dawn",
  ownerAlias: "jess.m",
  groupName: "Brisbane Birders",
  groupSlug: "brisbane-birders",
  shootingContext:
    "Lockyer Valley, first light. Bird was side-lit on a dead gum branch; shot handheld from the car window.",
  exif: "1/800s · f/6.3 · ISO 1600 · 500mm · Fujifilm X-H2S",
}

export const posts: StubPost[] = [
  {
    id: "p1",
    versionNumber: 1,
    versionNote: null,
    postedAt: "3 Oct 2026",
    critiqueRequested: true,
    critiqueCount: 3,
    appreciationCount: 11,
    scores: { exposure: 4.2, focus: 7.8, composition: 6.1, light: 5.5 },
    look: { brightness: 0.55, zoom: 1 },
  },
  {
    id: "p2",
    versionNumber: 2,
    versionNote: "Pulled the highlights back 1.5 stops and lifted the shadows after feedback on exposure.",
    postedAt: "10 Oct 2026",
    critiqueRequested: true,
    critiqueCount: 4,
    appreciationCount: 18,
    scores: { exposure: 7.1, focus: 7.9, composition: 6.3, light: 7.4 },
    look: { brightness: 1, zoom: 1 },
  },
  {
    id: "p3",
    versionNumber: 3,
    versionNote: "Tighter crop to put the bird on the left third, as two critics suggested.",
    postedAt: "18 Oct 2026",
    critiqueRequested: true,
    critiqueCount: 1,
    appreciationCount: 6,
    scores: { exposure: 7.3, focus: 8.0, composition: 7.8, light: 7.5 },
    look: { brightness: 1, zoom: 1.35 },
  },
]

export function findPost(id: string | undefined): StubPost {
  return posts.find(p => p.id === id) ?? posts[0]
}
