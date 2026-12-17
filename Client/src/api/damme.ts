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
  /** The species in the pond. */
  fiskeartId: number | null
  fiskeart: string | null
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
  /** Reason for a correction. Saved in the history when fishAmount or biomassKg changes. */
  note?: string | null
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

/** Deletes an empty pond. A pond that still has fish is refused with a ValidationError. */
export async function sletDam(damId: number): Promise<void> {
  const response = await fetch(`/api/damme/${damId}`, { method: 'DELETE', headers: await csrfHeaders() })

  checkSession(response)
  if (response.status === 400) {
    const problem: { errors?: Record<string, string[]> } = await response.json().catch(() => ({}))
    if (problem.errors) {
      throw new ValidationError(problem.errors)
    }
  }
  if (!response.ok && response.status !== 404) {
    throw new Error(`Kunne ikke slette dammen (${response.status})`)
  }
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

export type Fiskeart = { id: number; navn: string }

export type HaendelseType = 'indkoeb' | 'klaekning'

export type FjernType = 'doed' | 'salg' | 'fejlberegning'

export const haendelseNavn: Record<string, string> = {
  indkoeb: 'Indkøb',
  klaekning: 'Klækning',
  doed: 'Død',
  salg: 'Salg',
  fejlberegning: 'Fejlberegning',
  flyt_ud: 'Flyttet ud',
  flyt_ind: 'Flyttet ind',
  rettelse: 'Rettelse',
  proevevejning: 'Prøvevejning',
}

/** Event types where fish leave the pond. */
export const udTyper = new Set(['doed', 'salg', 'fejlberegning', 'flyt_ud'])

/** Fish into a pond. Give two of antalStk, gnsVaegtGr and biomasseKg; the server works out the third. */
export type TilfoejFisk = {
  type: HaendelseType
  dato: string
  fiskeartId: number | null
  antalStk: number | null
  gnsVaegtGr: number | null
  biomasseKg: number | null
  note: string | null
}

export type Haendelse = {
  id: number
  type: string
  dato: string
  fiskeart: string | null
  antalStk: number
  biomasseKg: number
  /** Null when a rettelse emptied the pond. */
  gnsVaegtGr: number | null
  note: string | null
  oprettet: string
  /** The other pond in a move. */
  modpartDamId: number | null
  modpartTank: string | null
  /** For a rettelse: the numbers before. antalStk and biomasseKg are the numbers after. */
  fraAntalStk: number | null
  fraBiomasseKg: number | null
}

/** Fish out of a pond. Give antalStk, biomasseKg or both; with one, the other comes from the pond's average weight. */
export type FjernFisk = {
  type: FjernType
  dato: string
  antalStk: number | null
  biomasseKg: number | null
  note: string | null
}

/** Fish to another pond. Same amounts as FjernFisk. */
export type FlytFisk = {
  tilDamId: number | null
  dato: string
  antalStk: number | null
  biomasseKg: number | null
  note: string | null
}

export type FlytResultat = { fra: Dam; til: Dam }

export async function fetchFiskearter(signal?: AbortSignal): Promise<Fiskeart[]> {
  const response = await fetch('/api/fiskearter', { signal })
  checkSession(response)
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fiskearter (${response.status})`)
  }
  return response.json()
}

/** POSTs a fish action for a pond and returns the JSON answer. Field errors become a ValidationError. */
async function postFisk<T>(damId: number, action: string, body: unknown, failure: string): Promise<T> {
  const response = await fetch(`/api/damme/${damId}/${action}`, {
    method: 'POST',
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
  if (response.status === 404) {
    throw new Error('Dammen findes ikke længere.')
  }
  if (!response.ok) {
    throw new Error(`${failure} (${response.status})`)
  }
  return response.json()
}

export function tilfoejFisk(damId: number, fisk: TilfoejFisk): Promise<Dam> {
  return postFisk(damId, 'fisk', fisk, 'Kunne ikke tilføje fiskene')
}

export function fjernFisk(damId: number, fisk: FjernFisk): Promise<Dam> {
  return postFisk(damId, 'fjern', fisk, 'Kunne ikke fjerne fiskene')
}

export function flytFisk(damId: number, fisk: FlytFisk): Promise<FlytResultat> {
  return postFisk(damId, 'flyt', fisk, 'Kunne ikke flytte fiskene')
}

export async function fetchHaendelser(damId: number, signal?: AbortSignal): Promise<Haendelse[]> {
  const response = await fetch(`/api/damme/${damId}/haendelser`, { signal })
  checkSession(response)
  if (response.status === 404) {
    throw new Error('Dammen findes ikke længere.')
  }
  if (!response.ok) {
    throw new Error(`Kunne ikke hente historikken (${response.status})`)
  }
  return response.json()
}

/** A sample weighing: antalStk fish from the pond weighing biomasseKg in total. */
export type Proevevejning = {
  dato: string
  antalStk: number
  biomasseKg: number
  note: string | null
}

/** The pond after a sample weighing, with feedback. Growth fields are null without an earlier weighing. */
export type ProevevejningResultat = {
  dam: Dam
  maaltGnsVaegtGr: number
  /** The pond's average weight before the weighing; null if it had no biomass. */
  beregnetGnsVaegtGr: number | null
  /** + heavier / − lighter than recorded, in %. */
  afvigelsePct: number | null
  foerBiomasseKg: number
  efterBiomasseKg: number
  forrigeDato: string | null
  forrigeGnsVaegtGr: number | null
  dage: number | null
  tilvaekstGrPrDag: number | null
  sgrPctPrDag: number | null
  besked: string
}

export function proevevejning(damId: number, vejning: Proevevejning): Promise<ProevevejningResultat> {
  return postFisk(damId, 'proevevejning', vejning, 'Kunne ikke gemme prøvevejningen')
}

/** Temperature and/or feed type for several ponds at once. null leaves that field as it is in each pond. */
export type FoderOgTemp = {
  damIds: number[]
  tempC: number | null
  foderId: number | null
}

/** Saves temperature and/or feed type for the chosen ponds and returns all the dambrug's ponds. */
export async function saetFoderOgTemp(body: FoderOgTemp): Promise<Dam[]> {
  const response = await fetch('/api/damme/foder-temperatur', {
    method: 'POST',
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
    throw new Error(`Kunne ikke gemme foder og temperatur (${response.status})`)
  }
  return response.json()
}
