import { useEffect, useState } from 'react'
import { fetchDamme, fetchFiskearter, fetchFoder, sletDam, ValidationError, type Dam, type Fiskeart, type Foder } from '../api/damme'
import { EditDamDialog } from '../components/EditDamDialog'
import { FjernFlytDialog } from '../components/FjernFlytDialog'
import { FoderTempDialog } from '../components/FoderTempDialog'
import { FodringsarkPage } from './FodringsarkPage'
import { FodringPage } from './FodringPage'
import { HistorikDialog } from '../components/HistorikDialog'
import { ProevevejningDialog } from '../components/ProevevejningDialog'
import { TilfoejFiskDialog } from '../components/TilfoejFiskDialog'
import { TidligereSedlerPage } from './TidligereSedlerPage'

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
  const [fiskearter, setFiskearter] = useState<Fiskeart[]>([])
  const [fiskDam, setFiskDam] = useState<Dam | null>(null)
  const [historikDam, setHistorikDam] = useState<Dam | null>(null)
  const [udtag, setUdtag] = useState<{ mode: 'fjern' | 'flyt'; dam: Dam } | null>(null)
  const [vejeDam, setVejeDam] = useState<Dam | null>(null)
  const [foderTemp, setFoderTemp] = useState(false)
  const [visning, setVisning] = useState<'damme' | 'fodringsark' | 'fodring' | 'tidligere'>('damme')
  // Bumped when coming back from a page that may have changed the ponds, so they are fetched again.
  const [hentDamme, setHentDamme] = useState(0)
  const [sletter, setSletter] = useState<number | null>(null)
  const [sletFejl, setSletFejl] = useState<string | null>(null)

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })

    Promise.all([fetchDamme(request.signal), fetchFoder(request.signal), fetchFiskearter(request.signal)])
      .then(([damme, foder, arter]) => {
        setFoder(foder)
        setFiskearter(arter)
        setState({ kind: 'loaded', damme })
      })
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Ukendt fejl' })
        }
      })

    return () => request.abort()
  }, [hentDamme])

  /** Puts updated ponds into the table. */
  function merge(...updated: Dam[]) {
    setState((current) => {
      if (current.kind !== 'loaded') return current
      const ids = new Set(updated.map((dam) => dam.id))
      const damme = current.damme.filter((dam) => !ids.has(dam.id))
      damme.push(...updated)
      damme.sort((a, b) => (a.tank ?? '').localeCompare(b.tank ?? '', 'da') || a.id - b.id)
      return { kind: 'loaded', damme }
    })
  }

  async function slet(dam: Dam) {
    if (!window.confirm(`Slet dam ${dam.tank ?? dam.id}? Dammens historik og registrerede fodringer slettes også.`)) return

    setSletter(dam.id)
    setSletFejl(null)
    try {
      await sletDam(dam.id)
      setState((current) =>
        current.kind === 'loaded' ? { kind: 'loaded', damme: current.damme.filter((d) => d.id !== dam.id) } : current)
    } catch (error) {
      setSletFejl(error instanceof ValidationError
        ? Object.values(error.errors)[0]?.[0] ?? error.message
        : error instanceof Error ? error.message : 'Ukendt fejl')
    } finally {
      setSletter(null)
    }
  }

  /** Puts updated ponds into the table and closes the dialog that saved them. */
  function saved(...updated: Dam[]) {
    merge(...updated)
    setEditing(undefined)
    setFiskDam(null)
    setUdtag(null)
  }

  return (
    <main>
      <header className="farm-header no-print">
        <div><h1>Mine damme</h1><p>{farmName}</p></div>
        <button type="button" onClick={onSignOut} disabled={signingOut}>
          {signingOut ? 'Logger ud…' : 'Log ud'}
        </button>
      </header>
      {sessionMessage && <p role="alert">{sessionMessage}</p>}

      {visning === 'fodringsark' && (
        <FodringsarkPage farmName={farmName} onBack={() => setVisning('damme')} onRegistrer={() => setVisning('fodring')} />
      )}
      {visning === 'tidligere' && (
        <TidligereSedlerPage farmName={farmName} onBack={() => setVisning('damme')} />
      )}
      {visning === 'fodring' && (
        <FodringPage onBack={() => {
          setVisning('damme')
          setHentDamme((current) => current + 1)
        }} />
      )}

      {visning === 'damme' && <>
        {state.kind === 'loading' && <p role="status">Henter damme…</p>}

        {state.kind === 'error' && <p role="alert">{state.message}</p>}

        {state.kind === 'loaded' && (
          <div className="pond-actions">
            <button type="button" className="add" onClick={() => setEditing(null)}>Tilføj dam</button>
            <button type="button" className="edit" onClick={() => setFoderTemp(true)} disabled={state.damme.length === 0}>
              Foder og temperatur
            </button>
            <button type="button" onClick={() => setVisning('fodringsark')} disabled={state.damme.length === 0}>
              Fodringsark
            </button>
            <button type="button" onClick={() => setVisning('tidligere')}>
              Tidligere fodersedler
            </button>
            <button type="button" onClick={() => setVisning('fodring')} disabled={state.damme.length === 0}>
              Registrer fodring
            </button>
          </div>
        )}

        {sletFejl && <p role="alert">{sletFejl}</p>}

        {state.kind === 'loaded' && state.damme.length === 0 && <p>Du har ingen damme endnu.</p>}

        {state.kind === 'loaded' && state.damme.length > 0 && (
          <div className="damme-tabel">
          <table>
            <thead>
              <tr>
                <th scope="col">Tank</th>
                <th scope="col">Art</th>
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
                  <td>{formatText(dam.fiskeart)}</td>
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
                  <td className="row-actions">
                    <button type="button" className="add" onClick={() => setFiskDam(dam)} aria-label={`Tilføj fisk til dam ${dam.tank ?? dam.id}`}>
                      Tilføj fisk
                    </button>
                    <button type="button" className="danger" onClick={() => setUdtag({ mode: 'fjern', dam })}
                      disabled={(dam.fishAmount ?? 0) === 0} aria-label={`Fjern fisk fra dam ${dam.tank ?? dam.id}`}>
                      Fjern fisk
                    </button>
                    <button type="button" onClick={() => setUdtag({ mode: 'flyt', dam })}
                      disabled={(dam.fishAmount ?? 0) === 0 || state.damme.length < 2} aria-label={`Flyt fisk fra dam ${dam.tank ?? dam.id}`}>
                      Flyt fisk
                    </button>
                    <button type="button" onClick={() => setVejeDam(dam)}
                      disabled={(dam.fishAmount ?? 0) === 0} aria-label={`Prøvevejning i dam ${dam.tank ?? dam.id}`}>
                      Prøvevejning
                    </button>
                    <button type="button" onClick={() => setHistorikDam(dam)} aria-label={`Historik for dam ${dam.tank ?? dam.id}`}>
                      Historik
                    </button>
                    <button type="button" className="edit" onClick={() => setEditing(dam)} aria-label={`Rediger dam ${dam.tank ?? dam.id}`}>
                      Rediger
                    </button>
                    {(dam.fishAmount ?? 0) === 0 && (
                      <button type="button" className="danger" onClick={() => slet(dam)} disabled={sletter === dam.id}
                        aria-label={`Slet dam ${dam.tank ?? dam.id}`}>
                        {sletter === dam.id ? 'Sletter…' : 'Slet'}
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          </div>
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

        {fiskDam && (
          <TilfoejFiskDialog
            key={fiskDam.id}
            dam={fiskDam}
            fiskearter={fiskearter}
            onSaved={saved}
            onClose={() => setFiskDam(null)}
          />
        )}

        {udtag && state.kind === 'loaded' && (
          <FjernFlytDialog
            key={`${udtag.mode}-${udtag.dam.id}`}
            mode={udtag.mode}
            dam={udtag.dam}
            damme={state.damme}
            onSaved={(damme) => saved(...damme)}
            onClose={() => setUdtag(null)}
          />
        )}

        {foderTemp && state.kind === 'loaded' && (
          <FoderTempDialog
            damme={state.damme}
            foder={foder}
            onSaved={(damme) => {
              merge(...damme)
              setFoderTemp(false)
            }}
            onClose={() => setFoderTemp(false)}
          />
        )}

        {vejeDam && (
          <ProevevejningDialog
            key={vejeDam.id}
            dam={vejeDam}
            onWeighed={(dam) => merge(dam)}
            onClose={() => setVejeDam(null)}
          />
        )}

        {historikDam && (
          <HistorikDialog key={historikDam.id} dam={historikDam} onClose={() => setHistorikDam(null)} />
        )}
      </>}
    </main>
  )
}
