import { checkSession, csrfHeaders } from './auth'
import { ValidationError } from './damme'
import type { FodringsarkDoede } from './fodringsark'

/** A pond with fish on the day to register: its numbers now and what the feeding sheet suggests. */
export type FodringDam = {
  damId: number
  tank: string | null
  antalStk: number
  biomasseKg: number
  gnsVaegtGr: number | null
  fodertype: string | null
  pilleMm: number | null
  foreslaaetKg: number | null
  besked: string | null
}

/**
 * fodretTil: last registered day (null: not started). dato: the next day to register, or null when every
 * day up to today is registered.
 */
export type FodringDag = {
  fodretTil: string | null
  dato: string | null
  idag: string
  damme: FodringDam[]
}

/** One pond's numbers. fodretKg null: as the sheet said. doedeKg null: from the pond's average weight. */
export type RegistrerDam = {
  damId: number
  fodretKg: number | null
  doedeStk: number | null
  doedeKg: number | null
  note: string | null
}

export type RegistrerTilResultat = {
  dage: number
  naeste: FodringDag
}

/** How far back the first registered day may be; the server checks the same. */
export const MAX_DAGE_TILBAGE = 60

export async function fetchFodringDag(foersteDag: string | null, signal?: AbortSignal): Promise<FodringDag> {
  const url = foersteDag ? `/api/fodring?foersteDag=${encodeURIComponent(foersteDag)}` : '/api/fodring'
  const response = await fetch(url, { signal })
  checkSession(response)
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fodringen (${response.status})`)
  }
  return response.json()
}

async function post<T>(path: string, body: unknown, failure: string): Promise<T> {
  const response = await fetch(path, {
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
    throw new Error(`${failure} (${response.status})`)
  }
  return response.json()
}

/** Registers one day. Ponds not in `damme` are fed as the sheet said, with no deaths. Returns the next day. */
export function registrerDag(dato: string, damme: RegistrerDam[]): Promise<FodringDag> {
  return post('/api/fodring/dag', { dato, damme }, 'Kunne ikke gemme dagen')
}

/** Registers every day up to tilDato as the sheet said. fraDato is only used if nothing is registered yet. */
export function registrerTil(fraDato: string | null, tilDato: string): Promise<RegistrerTilResultat> {
  return post('/api/fodring/til', { fraDato, tilDato }, 'Kunne ikke gemme dagene')
}

/** Undoes the last registered day: the ponds get back their fish and biomass. Returns that day, ready to register again. */
export function fortrydSidsteDag(): Promise<FodringDag> {
  return post('/api/fodring/fortryd', {}, 'Kunne ikke fortryde dagen')
}

/** One registered day in a pond. foreslaaetKg is what the sheet said; tilvaekstKg the growth it gave. */
export type FodringHistorik = {
  dato: string
  fodertype: string | null
  foderKg: number
  foreslaaetKg: number | null
  tilvaekstKg: number
  doedeStk: number
  doedeKg: number
  note: string | null
}

export async function fetchFodringer(damId: number, signal?: AbortSignal): Promise<FodringHistorik[]> {
  const response = await fetch(`/api/damme/${damId}/fodringer`, { signal })
  checkSession(response)
  if (response.status === 404) {
    throw new Error('Dammen findes ikke længere.')
  }
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fodringerne (${response.status})`)
  }
  return response.json()
}

/** One pond on an earlier feeding sheet: its numbers that morning, what the sheet said and what was fed. */
export type TidligereSeddelDam = {
  damId: number
  tank: string | null
  fodertype: string | null
  tempC: number | null
  antalStk: number
  biomasseKg: number
  gnsVaegtGr: number | null
  pilleMm: number | null
  foreslaaetKg: number | null
  fodretKg: number
  note: string | null
}

/** A registered day's feeding sheet. foerste/sidste: the registered days there are (null if none). */
export type TidligereSeddel = {
  dato: string | null
  foerste: string | null
  sidste: string | null
  fodringerPrDag: number
  damme: TidligereSeddelDam[]
  doede: FodringsarkDoede[]
}

/** The feeding sheet of a registered day; null gives the last registered day. */
export async function fetchTidligereSeddel(dato: string | null, signal?: AbortSignal): Promise<TidligereSeddel> {
  const url = dato ? `/api/fodring/sedler?dato=${encodeURIComponent(dato)}` : '/api/fodring/sedler'
  const response = await fetch(url, { signal })
  checkSession(response)
  if (response.status === 400) {
    const problem: { errors?: Record<string, string[]> } = await response.json().catch(() => ({}))
    if (problem.errors) {
      throw new ValidationError(problem.errors)
    }
  }
  if (!response.ok) {
    throw new Error(`Kunne ikke hente fodersedlen (${response.status})`)
  }
  return response.json()
}
