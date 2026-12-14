export type Session = { name: string }

export async function csrfHeaders(signal?: AbortSignal): Promise<Record<string, string>> {
  const response = await fetch('/api/auth/csrf', { signal, cache: 'no-store' })
  if (!response.ok) throw new Error('Kunne ikke kontakte serveren. Prøv igen.')
  const { token }: { token: string } = await response.json()
  return { 'X-CSRF-Token': token }
}

export async function getSession(signal?: AbortSignal): Promise<Session | null> {
  const response = await fetch('/api/auth/session', { signal, cache: 'no-store' })
  if (response.status === 401) return null
  if (!response.ok) throw new Error('Kunne ikke hente din session. Prøv igen.')
  return response.json()
}

export async function login(email: string, password: string): Promise<Session> {
  const response = await fetch('/api/auth/login', {
    method: 'POST',
    headers: { ...await csrfHeaders(), 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  })
  if (response.status === 401) throw new Error('Forkert e-mail eller adgangskode.')
  if (response.status === 429) throw new Error('For mange forsøg. Vent et minut, og prøv igen.')
  if (!response.ok) throw new Error('Kunne ikke logge ind. Prøv igen.')
  return response.json()
}

export async function logout(): Promise<void> {
  const response = await fetch('/api/auth/logout', { method: 'POST', headers: await csrfHeaders() })
  if (!response.ok && response.status !== 401) throw new Error('Kunne ikke logge ud. Prøv igen.')
}

export function checkSession(response: Response) {
  if (response.status !== 401) return
  window.dispatchEvent(new Event('dambrug:session-expired'))
  throw new Error('Din session er udløbet. Log ind igen.')
}
