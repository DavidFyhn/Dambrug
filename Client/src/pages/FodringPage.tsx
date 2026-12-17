import { useEffect, useState, type FormEvent } from 'react'
import { ValidationError } from '../api/damme'
import {
  fetchFodringDag, fortrydSidsteDag, MAX_DAGE_TILBAGE, registrerDag, registrerTil,
  type FodringDag, type RegistrerDam,
} from '../api/fodring'

type Props = {
  onBack: () => void
}

type State =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; dag: FodringDag }

/** What the user has typed for a pond; empty strings mean "as the sheet said" / no deaths. */
type Linje = { fodret: string; doedeStk: string; doedeKg: string; note: string }

const kg = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
const langDato = new Intl.DateTimeFormat('da-DK', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })

const tilDato = (value: string) => new Date(`${value}T00:00:00`)

/** Today plus the given days, as yyyy-mm-dd. */
function omDage(dage: number) {
  const d = new Date()
  d.setDate(d.getDate() + dage)
  return d.toLocaleDateString('sv-SE')
}

/** Days from `fra` to `til`, both included. */
function antalDage(fra: string, til: string) {
  return Math.round((tilDato(til).getTime() - tilDato(fra).getTime()) / 86_400_000) + 1
}

function linjer(dag: FodringDag): Record<number, Linje> {
  return Object.fromEntries(dag.damme.map((dam) => [dam.damId, {
    fodret: dam.foreslaaetKg === null ? '' : String(dam.foreslaaetKg),
    doedeStk: '',
    doedeKg: '',
    note: '',
  }]))
}

const tal = (value: string) => (value.trim() === '' ? null : Number(value))

export function FodringPage({ onBack }: Props) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [foersteDag, setFoersteDag] = useState<string | null>(null)
  const [reload, setReload] = useState(0)
  const [form, setForm] = useState<Record<number, Linje>>({})
  const [tilDag, setTilDag] = useState(() => omDage(0))
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saved, setSaved] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  function vis(dag: FodringDag) {
    setState({ kind: 'loaded', dag })
    setForm(linjer(dag))
    setTilDag(dag.idag)
  }

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })
    fetchFodringDag(foersteDag, request.signal)
      .then(vis)
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Ukendt fejl' })
        }
      })
    return () => request.abort()
  }, [foersteDag, reload])

  function felt(damId: number, navn: keyof Linje) {
    return (event: { target: { value: string } }) =>
      setForm((current) => ({ ...current, [damId]: { ...current[damId], [navn]: event.target.value } }))
  }

  function fejl(error: unknown) {
    if (error instanceof ValidationError) {
      setErrors(Object.fromEntries(Object.entries(error.errors).map(([key, messages]) => [key, messages[0]])))
      setMessage(error.message)
    } else {
      setMessage(error instanceof Error ? error.message : 'Ukendt fejl')
    }
  }

  async function gemDag(event: FormEvent) {
    event.preventDefault()
    if (state.kind !== 'loaded' || state.dag.dato === null) return
    const dato = state.dag.dato

    const damme: RegistrerDam[] = state.dag.damme.map((dam) => {
      const linje = form[dam.damId]
      return {
        damId: dam.damId,
        fodretKg: tal(linje.fodret) ?? 0,
        doedeStk: tal(linje.doedeStk),
        doedeKg: tal(linje.doedeKg),
        note: linje.note.trim() === '' ? null : linje.note,
      }
    })

    setSaving(true)
    setErrors({})
    setMessage(null)
    try {
      vis(await registrerDag(dato, damme))
      setSaved(`${langDato.format(tilDato(dato))} er gemt.`)
      setFoersteDag(null)
    } catch (error) {
      fejl(error)
    } finally {
      setSaving(false)
    }
  }

  async function gemAlle() {
    if (state.kind !== 'loaded' || state.dag.dato === null) return
    const dage = antalDage(state.dag.dato, tilDag)
    if (!window.confirm(`Registrer ${dage} ${dage === 1 ? 'dag' : 'dage'} som sedlen sagde: foreslået foder og ingen døde?`)) return

    setSaving(true)
    setErrors({})
    setMessage(null)
    try {
      const result = await registrerTil(state.dag.fodretTil === null ? state.dag.dato : null, tilDag)
      vis(result.naeste)
      setSaved(`${result.dage} ${result.dage === 1 ? 'dag' : 'dage'} er registreret som sedlen sagde.`)
      setFoersteDag(null)
    } catch (error) {
      fejl(error)
      setReload((current) => current + 1)
    } finally {
      setSaving(false)
    }
  }

  async function fortryd() {
    if (state.kind !== 'loaded' || state.dag.fodretTil === null) return
    const dato = langDato.format(tilDato(state.dag.fodretTil))
    if (!window.confirm(`Fortryd ${dato}? Dammene får fisk og biomasse tilbage, som før dagen blev registreret.`)) return

    setSaving(true)
    setErrors({})
    setMessage(null)
    setSaved(null)
    try {
      vis(await fortrydSidsteDag())
      setSaved(`${dato} er fortrudt. Registrér den igen herunder.`)
      setFoersteDag(null)
    } catch (error) {
      fejl(error)
      setReload((current) => current + 1)
    } finally {
      setSaving(false)
    }
  }

  return (
    <>
      <div className="pond-actions">
        <button type="button" onClick={onBack}>← Tilbage til damme</button>
      </div>

      <h2>Registrer fodring og døde</h2>

      {state.kind === 'loading' && <p role="status">Henter…</p>}
      {state.kind === 'error' && <p role="alert">{state.message}</p>}

      {state.kind === 'loaded' && (
        <>
          <p>
            {state.dag.fodretTil
              ? <>Registreret til og med <strong>{langDato.format(tilDato(state.dag.fodretTil))}</strong>.</>
              : 'Der er ikke registreret nogen dage endnu.'}
            {state.dag.fodretTil && (
              <>{' '}<button type="button" className="danger" onClick={fortryd} disabled={saving}>Fortryd sidste dag</button></>
            )}
          </p>
          {state.dag.dato === null && (errors.dato || message) && <p role="alert">{errors.dato ?? message}</p>}
          {saved && <p className="summary" role="status">{saved}</p>}

          {state.dag.dato === null ? (
            <p>Alle dage til og med i dag er registreret. Kom tilbage i morgen, eller når sedlens dage er gået.</p>
          ) : (
            <>
              {state.dag.fodretTil === null && (
                <div className="ark-indstilling">
                  <label>
                    Første dag, der skal registreres{' '}
                    <input type="date" className="dato" value={state.dag.dato}
                      min={omDage(-MAX_DAGE_TILBAGE)} max={state.dag.idag}
                      onChange={(e) => e.target.value && setFoersteDag(e.target.value)} />
                  </label>
                  <small>Vælg den dag, sedlen startede. Derefter går det én dag ad gangen.</small>
                </div>
              )}

              <form onSubmit={gemDag} noValidate>
                <h3>{langDato.format(tilDato(state.dag.dato))}</h3>
                <p className="hint">
                  Fodret er udfyldt med det, sedlen sagde. Ret det, hvis der blev fodret noget andet, og skriv døde fra sedlen.
                  Tomme døde-kg regnes ud fra dammens gennemsnitsvægt.
                </p>

                {state.dag.damme.length === 0 ? (
                  <p>Der er ingen damme med fisk.</p>
                ) : (
                  <div className="table-scroll">
                    <table className="fodring">
                      <thead>
                        <tr>
                          <th scope="col">Dam</th>
                          <th scope="col" className="num">Antal</th>
                          <th scope="col" className="num">Kg</th>
                          <th scope="col" className="num">G/stk</th>
                          <th scope="col" className="num">Pille</th>
                          <th scope="col" className="num">Sedlen (kg)</th>
                          <th scope="col">Fodret (kg)</th>
                          <th scope="col">Døde stk</th>
                          <th scope="col">Døde kg</th>
                          <th scope="col">Note</th>
                        </tr>
                      </thead>
                      <tbody>
                        {state.dag.damme.map((dam) => {
                          const linje = form[dam.damId] ?? { fodret: '', doedeStk: '', doedeKg: '', note: '' }
                          const navn = dam.tank ?? `#${dam.damId}`
                          const fejlTekst = (key: string) => errors[`${dam.damId}.${key}`]
                          const stk = tal(linje.doedeStk)
                          const autoKg = stk && dam.gnsVaegtGr ? (stk * dam.gnsVaegtGr) / 1000 : null
                          return (
                            <tr key={dam.damId}>
                              <th scope="row">{navn}</th>
                              <td className="num">{whole.format(dam.antalStk)}</td>
                              <td className="num">{number.format(dam.biomasseKg)}</td>
                              <td className="num">{dam.gnsVaegtGr === null ? '–' : number.format(dam.gnsVaegtGr)}</td>
                              <td className="num">{dam.pilleMm === null ? '–' : `${number.format(dam.pilleMm)} mm`}</td>
                              <td className="num">
                                {dam.foreslaaetKg === null
                                  ? <small title={dam.besked ?? undefined}>–</small>
                                  : kg.format(dam.foreslaaetKg)}
                              </td>
                              <td>
                                <input type="number" inputMode="decimal" min={0} step={0.001} value={linje.fodret}
                                  placeholder="0" onChange={felt(dam.damId, 'fodret')} aria-label={`Fodret kg i ${navn}`}
                                  aria-invalid={Boolean(fejlTekst('fodretKg'))} />
                                {fejlTekst('fodretKg') && <small className="field-error">{fejlTekst('fodretKg')}</small>}
                              </td>
                              <td>
                                <input type="number" inputMode="numeric" min={0} step={1} value={linje.doedeStk}
                                  placeholder="0" onChange={felt(dam.damId, 'doedeStk')} aria-label={`Døde stk i ${navn}`}
                                  aria-invalid={Boolean(fejlTekst('doedeStk'))} />
                                {fejlTekst('doedeStk') && <small className="field-error">{fejlTekst('doedeStk')}</small>}
                              </td>
                              <td>
                                <input type="number" inputMode="decimal" min={0} step={0.001} value={linje.doedeKg}
                                  placeholder={autoKg === null ? '' : number.format(autoKg)}
                                  onChange={felt(dam.damId, 'doedeKg')} aria-label={`Døde kg i ${navn}`}
                                  aria-invalid={Boolean(fejlTekst('doedeKg'))} />
                                {fejlTekst('doedeKg') && <small className="field-error">{fejlTekst('doedeKg')}</small>}
                              </td>
                              <td>
                                <input value={linje.note} maxLength={500} onChange={felt(dam.damId, 'note')}
                                  aria-label={`Note til ${navn}`} />
                                {fejlTekst('note') && <small className="field-error">{fejlTekst('note')}</small>}
                              </td>
                            </tr>
                          )
                        })}
                      </tbody>
                    </table>
                  </div>
                )}

                {(errors.dato || errors.damme) && <p role="alert">{errors.dato ?? errors.damme}</p>}
                {message && !errors.dato && !errors.damme && <p role="alert">{message}</p>}

                <div className="actions">
                  <button type="submit" className="primary" disabled={saving}>
                    {saving ? 'Gemmer…' : 'Gem dagen og gå til næste'}
                  </button>
                </div>
              </form>

              <div className="ark-indstilling alle-dage">
                <span>Eller registrér alle dage til og med</span>
                <input type="date" className="dato" value={tilDag} min={state.dag.dato} max={state.dag.idag}
                  onChange={(e) => e.target.value && setTilDag(e.target.value)} aria-label="Til og med dato" />
                <button type="button" onClick={gemAlle} disabled={saving || tilDag < state.dag.dato}>
                  Registrér {antalDage(state.dag.dato, tilDag)} {antalDage(state.dag.dato, tilDag) === 1 ? 'dag' : 'dage'} som sedlen sagde
                </button>
                {(errors.tilDato || errors.fraDato) && <small className="field-error">{errors.tilDato ?? errors.fraDato}</small>}
                <small>Bruger det foreslåede foder og ingen døde. Har der været døde, så registrér de dage én ad gangen.</small>
              </div>
            </>
          )}
        </>
      )}
    </>
  )
}
