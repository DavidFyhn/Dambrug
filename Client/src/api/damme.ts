import { checkSession, csrfHeaders } from './auth'

export type Dam = {
  id: number
  tank: string | null
  status: string | null
  fishAmount: number | null
  avgWeightGr: number | null
  biomassKg: number | null
  tempC: number | null
  feedFedKg: number | null
  foderId: number | null
  fodertype: string | null
  feeder: string | null
  pipe: string | null
  sidsteUpdateDato: string | null
  /** Best Practice FCR at the current average weight. */
  fcr: number | null
  /** Recommended feed per day in % of biomass at 100 % growth. */
  anbefalingPct: number | null
  /** Recommended pellet size (mm) for the fish size. */
  anbefaletPilleMm: number | null
  /** Suggested feed per day (kg). */
  foderForslagKg: number | null
  /** Expected growth per day (kg) when fed the suggestion. */
  forventetTilvaekstKg: number | null
  /** Why there is no suggestion, if there isn't one. */
  forslagBesked: string | null
}

export type UpdateDam = {
  tank: string
  status: string
  fishAmount: number
  biomassKg: number
  tempC: number | null
  feedFedKg: number
  foderId: number | null
  feeder: string | null
  pipe: string | null
}

export type Foder = {
  id: number
  fodertype: string
  foderkoefficient: number | null
  pilleStorrelseMm: number | null
}

/** Field errors from the server, keyed by field name (e.g. "tank"). */
export class ValidationError extends Error {
  constructor(public readonly errors: Record<string, string[]>) {
    super('Nogle felter er ikke udfyldt korrekt.')
  }
}

export async function fetchDamme(signal?: AbortSignal): Promise<Dam[]> {
  const response = await fetch('/api/damme', { signal })
  checkSession(response)
  if (!response.ok) {
    throw new Error(`Kunne ikke hente damme (${response.status})`)
  }
  return response.json()
}

export function createDam(dam: UpdateDam): Promise<Dam> {
  return saveDam('/api/damme', 'POST', dam)
}

export function updateDam(damId: number, dam: UpdateDam): Promise<Dam> {
  return saveDam(`/api/damme/${damId}`, 'PUT', dam)
}

async function saveDam(url: string, method: 'POST' | 'PUT', dam: UpdateDam): Promise<Dam> {
  const response = await fetch(url, {
    method,
    headers: { ...await csrfHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify(dam),
  })

  checkSession(response)
  if (response.status === 400) {
    const problem: { errors?: Record<string, string[]> } = await response.json().catch(() => ({}))
    if (problem.errors) {
      throw new ValidationError(problem.errors)
    }
  }
  if (method === 'PUT' && response.status === 404) {
    throw new Error('Dammen findes ikke længere.')
  }
  if (!response.ok) {
    throw new Error(`Kunne ikke gemme dammen (${response.status})`)
  }
  return response.json()
}

export async function fetchFoder(signal?: AbortSignal): Promise<Foder[]> {
  const response = await fetch('/api/foder', { signal })
  checkSession(response)
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fodertyper (${response.status})`)
  }
  return response.json()
}
