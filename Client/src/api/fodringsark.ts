import { checkSession, csrfHeaders } from './auth'
import { ValidationError } from './damme'

/** One day of a pond: expected biomass and weight that morning, and the feed for the day. */
export type FodringsarkDag = {
  dato: string
  biomasseKg: number
  gnsVaegtGr: number
  foderKg: number
  pilleMm: number | null
  /** Only on an earlier, registered day: what was actually fed, when it differs from what the sheet said. */
  fodretKg?: number
  /** Only on an earlier, registered day: the note written when it was registered. */
  note?: string
}

/** One pond. biomasseKg and gnsVaegtGr are its numbers now. If dage stops early or is empty, besked says why. */
export type FodringsarkDam = {
  damId: number
  tank: string | null
  fodertype: string | null
  tempC: number | null
  antalStk: number
  biomasseKg: number
  gnsVaegtGr: number | null
  /** Pellet size for the fish now, when the feeding table knows it (also if the temperature is outside it). */
  pilleMm: number | null
  dage: FodringsarkDag[]
  besked: string | null
}

/** Dead fish already registered in a pond on one of the sheet's days (e.g. with "Fjern fisk"). */
export type FodringsarkDoede = {
  damId: number
  dato: string
  antalStk: number
  biomasseKg: number
}

/** The feeding sheet: `dage` days from `fra` to `til`, for every pond with fish. */
export type Fodringsark = {
  fra: string
  til: string
  dage: number
  damme: FodringsarkDam[]
  /** How many times a day the fish are fed; the sheet splits the day's feed between them. */
  fodringerPrDag: number
  /** Deaths already registered on the sheet's days; the printed sheet writes them in the Døde columns. */
  doede: FodringsarkDoede[]
}

export async function fetchFodringsark(signal?: AbortSignal): Promise<Fodringsark> {
  const response = await fetch('/api/fodringsark', { signal })
  checkSession(response)
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fodringsarket (${response.status})`)
  }
  return response.json()
}

/** Sets how often a new feeding sheet is made, in days (1-31). */
export function saetFodringsarkDage(dage: number): Promise<void> {
  return put('/api/fodringsark/dage', { dage })
}

/** Sets how many times a day the fish are fed (1-12). */
export function saetFodringerPrDag(fodringer: number): Promise<void> {
  return put('/api/fodringsark/fodringer', { fodringer })
}

async function put(path: string, body: unknown): Promise<void> {
  const response = await fetch(path, {
    method: 'PUT',
    headers: { ...await csrfHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })

  checkSession(response)
  if (response.status === 400) {
    const problem: { errors?: Record<string, string[]> } = await response.json().catch(() => ({}))
    if (problem.errors) {
      throw new ValidationError(problem.errors)
    }
  }
  if (!response.ok) {
    throw new Error(`Kunne ikke gemme indstillingen (${response.status})`)
  }
}
