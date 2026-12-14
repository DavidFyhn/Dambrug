import { useEffect, useState } from 'react'
import { fetchDamme, fetchFoder, type Dam, type Foder } from '../api/damme'
import { EditDamDialog } from '../components/EditDamDialog'

type State =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; damme: Dam[] }

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })
const dateTime = new Intl.DateTimeFormat('da-DK', { dateStyle: 'short', timeStyle: 'short' })

function formatNumber(value: number | null) {
  return value === null ? '–' : number.format(value)
}

function formatText(value: string | null) {
  return value === null || value === '' ? '–' : value
}

function formatDate(value: string | null) {
  return value === null ? '–' : dateTime.format(new Date(value))
}

type Props = {
  farmName: string
  onSignOut: () => void
  signingOut: boolean
  sessionMessage: string
}

export function DammePage({ farmName, onSignOut, signingOut, sessionMessage }: Props) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [foder, setFoder] = useState<Foder[]>([])
  const [editing, setEditing] = useState<Dam | null | undefined>(undefined)

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })

    Promise.all([fetchDamme(request.signal), fetchFoder(request.signal)])
      .then(([damme, foder]) => {
        setFoder(foder)
        setState({ kind: 'loaded', damme })
      })
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Ukendt fejl' })
        }
      })

    return () => request.abort()
  }, [])

  function saved(updated: Dam) {
    setState((current) => {
      if (current.kind !== 'loaded') return current
      const damme = current.damme.filter((dam) => dam.id !== updated.id)
      damme.push(updated)
      damme.sort((a, b) => (a.tank ?? '').localeCompare(b.tank ?? '', 'da') || a.id - b.id)
      return { kind: 'loaded', damme }
    })
    setEditing(undefined)
  }

  return (
    <main>
      <header className="farm-header">
        <div><h1>Mine damme</h1><p>{farmName}</p></div>
        <button type="button" onClick={onSignOut} disabled={signingOut}>
          {signingOut ? 'Logger ud…' : 'Log ud'}
        </button>
      </header>
      {sessionMessage && <p role="alert">{sessionMessage}</p>}

      {state.kind === 'loading' && <p role="status">Henter damme…</p>}

      {state.kind === 'error' && <p role="alert">{state.message}</p>}

      {state.kind === 'loaded' && (
        <div className="pond-actions">
          <button type="button" className="add" onClick={() => setEditing(null)}>Tilføj dam</button>
        </div>
      )}

      {state.kind === 'loaded' && state.damme.length === 0 && <p>Du har ingen damme endnu.</p>}

      {state.kind === 'loaded' && state.damme.length > 0 && (
        <table>
          <thead>
            <tr>
              <th scope="col">Tank</th>
              <th scope="col">Status</th>
              <th scope="col" className="num">Antal fisk</th>
              <th scope="col" className="num">Gns. vægt (g)</th>
              <th scope="col" className="num"><abbr title="Foderkvotient (Best Practice) ved nuværende vægt">FCR</abbr></th>
              <th scope="col" className="num"><abbr title="Anbefalet foder pr. dag i % af biomassen ved 100 % vækst">Foder %/dag</abbr></th>
              <th scope="col" className="num"><abbr title="Biomasse × foder %/dag">Foderforslag (kg/dag)</abbr></th>
              <th scope="col" className="num"><abbr title="Foderforslag ÷ FCR">Forv. tilvækst (kg/dag)</abbr></th>
              <th scope="col" className="num">Pille (mm)</th>
              <th scope="col" className="num">Biomasse (kg)</th>
              <th scope="col" className="num">Temp. (°C)</th>
              <th scope="col" className="num">Fodret (kg)</th>
              <th scope="col">Fodertype</th>
              <th scope="col">Feeder</th>
              <th scope="col">Pipe</th>
              <th scope="col">Sidst opdateret</th>
              <th scope="col"><span className="visually-hidden">Handlinger</span></th>
            </tr>
          </thead>
          <tbody>
            {state.damme.map((dam) => (
              <tr key={dam.id}>
                <th scope="row">{formatText(dam.tank)}</th>
                <td>{formatText(dam.status)}</td>
                <td className="num">{formatNumber(dam.fishAmount)}</td>
                <td className="num">{formatNumber(dam.avgWeightGr)}</td>
                <td className="num">{formatNumber(dam.fcr)}</td>
                {dam.forslagBesked ? (
                  <td colSpan={3} className="note">{dam.forslagBesked}</td>
                ) : (
                  <>
                    <td className="num">{formatNumber(dam.anbefalingPct)}</td>
                    <td className="num">{formatNumber(dam.foderForslagKg)}</td>
                    <td className="num">{formatNumber(dam.forventetTilvaekstKg)}</td>
                  </>
                )}
                <td className="num">{formatNumber(dam.anbefaletPilleMm)}</td>
                <td className="num">{formatNumber(dam.biomassKg)}</td>
                <td className="num">{formatNumber(dam.tempC)}</td>
                <td className="num">{formatNumber(dam.feedFedKg)}</td>
                <td>{formatText(dam.fodertype)}</td>
                <td>{formatText(dam.feeder)}</td>
                <td>{formatText(dam.pipe)}</td>
                <td>{formatDate(dam.sidsteUpdateDato)}</td>
                <td>
                  <button type="button" onClick={() => setEditing(dam)} aria-label={`Rediger dam ${dam.tank ?? dam.id}`}>
                    Rediger
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {editing !== undefined && (
        <EditDamDialog
          key={editing?.id ?? 'new'}
          dam={editing}
          foder={foder}
          onSaved={saved}
          onClose={() => setEditing(undefined)}
        />
      )}
    </main>
  )
}
