import { checkSession, csrfHeaders } from './auth'
import { ValidationError } from './damme'

/** One day of a pond: expected biomass and weight that morning, and the feed for the day. */
export type FodringsarkDag = {
  dato: string
  biomasseKg: number
  gnsVaegtGr: number
  foderKg: number
  pilleMm: number | null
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

/** The feeding sheet: `dage` days from `fra` to `til`, for every pond with fish. */
export type Fodringsark = {
  fra: string
  til: string
  dage: number
  damme: FodringsarkDam[]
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
export async function saetFodringsarkDage(dage: number): Promise<void> {
  const response = await fetch('/api/fodringsark/dage', {
    method: 'PUT',
    headers: { ...await csrfHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify({ dage }),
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
