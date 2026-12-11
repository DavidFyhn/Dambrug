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

export function DammePage({ dambrugId }: { dambrugId: number }) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [foder, setFoder] = useState<Foder[]>([])
  const [editing, setEditing] = useState<Dam | null>(null)

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })

    Promise.all([fetchDamme(dambrugId, request.signal), fetchFoder(request.signal)])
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
  }, [dambrugId])

  function saved(updated: Dam) {
    setState((current) =>
      current.kind === 'loaded'
        ? { kind: 'loaded', damme: current.damme.map((dam) => (dam.id === updated.id ? updated : dam)) }
        : current,
    )
    setEditing(null)
  }

  return (
    <main>
      <h1>Mine damme</h1>

      {state.kind === 'loading' && <p role="status">Henter damme…</p>}

      {state.kind === 'error' && <p role="alert">{state.message}</p>}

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

      {editing && (
        <EditDamDialog
          key={editing.id}
          dambrugId={dambrugId}
          dam={editing}
          foder={foder}
          onSaved={saved}
          onClose={() => setEditing(null)}
        />
      )}
    </main>
  )
}
