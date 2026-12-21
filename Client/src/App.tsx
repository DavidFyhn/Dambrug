import { useEffect, useState, type FormEvent } from 'react'
import { getSession, login, logout, type Session } from './api/auth'
import { DammePage } from './pages/DammePage'

export function App() {
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(true)
  const [ready, setReady] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getSession(controller.signal)
      .then((current) => {
        setSession(current)
        setReady(true)
      })
      .catch(() => {
        if (!controller.signal.aborted) setMessage('Kunne ikke forbinde til serveren.')
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [retry])

  useEffect(() => {
    function expired() {
      setSession(null)
      setMessage('Din session er udløbet. Log ind igen.')
    }
    window.addEventListener('dambrug:session-expired', expired)
    return () => window.removeEventListener('dambrug:session-expired', expired)
  }, [])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const values = new FormData(form)
    setBusy(true)
    setMessage('')
    try {
      setSession(await login(String(values.get('email')), String(values.get('password'))))
    } catch (error) {
      setMessage(error instanceof Error ? error.message : 'Kunne ikke logge ind.')
    } finally {
      const field = form.elements.namedItem('password')
      if (field instanceof HTMLInputElement) field.value = ''
      setBusy(false)
    }
  }

  async function signOut() {
    setBusy(true)
    setMessage('')
    try {
      await logout()
      setSession(null)
    } catch (error) {
      setMessage(error instanceof Error ? error.message : 'Kunne ikke logge ud.')
    } finally {
      setBusy(false)
    }
  }

  if (loading) return <main><p role="status">Henter session…</p></main>
  if (!ready) return (
    <main>
      <p role="alert">{message}</p>
      <button type="button" onClick={() => {
        setMessage('')
        setLoading(true)
        setRetry((current) => current + 1)
      }}>Prøv igen</button>
    </main>
  )
  if (session) return (
    <DammePage
      farmName={session.name}
      onSignOut={signOut}
      signingOut={busy}
      sessionMessage={message}
    />
  )

  return (
    <main className="login">
      <h1>Log ind på FishFeeder</h1>
      <form onSubmit={submit}>
        <label className="field">
          <span>E-mail</span>
          <input name="email" type="email" autoComplete="username" maxLength={254} required />
        </label>
        <label className="field">
          <span>Adgangskode</span>
          <input name="password" type="password" autoComplete="current-password" maxLength={256} required />
        </label>
        <button type="submit" className="primary" disabled={busy}>{busy ? 'Logger ind…' : 'Log ind'}</button>
      </form>
      {message && <p role="alert">{message}</p>}
    </main>
  )
}
