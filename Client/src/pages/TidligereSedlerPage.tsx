import { useEffect, useState } from 'react'
import { ValidationError } from '../api/damme'
import { fetchTidligereSeddel, type TidligereSeddel } from '../api/fodring'
import type { Fodringsark } from '../api/fodringsark'
import { FoderseddelPreview } from '../components/FoderseddelPreview'

type Props = {
  farmName: string
  onBack: () => void
}

type State =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; seddel: TidligereSeddel }

const kg = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const doedeKg = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 3 })
const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
const langDato = new Intl.DateTimeFormat('da-DK', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })

const tilDato = (value: string) => new Date(`${value}T00:00:00`)

/** The date the given number of days from `dato`, as yyyy-mm-dd. */
function flyt(dato: string, dage: number) {
  const d = tilDato(dato)
  d.setDate(d.getDate() + dage)
  return d.toLocaleDateString('sv-SE')
}

/**
 * The registered day in the shape of a one-day feeding sheet, so it prints like the other fodersedler:
 * Foder kg is what the sheet said, with what was fed in the note when it differs.
 */
function somArk(seddel: TidligereSeddel, dato: string): Fodringsark {
  return {
    fra: dato,
    til: dato,
    dage: 1,
    fodringerPrDag: seddel.fodringerPrDag,
    doede: seddel.doede,
    damme: seddel.damme.map((dam) => ({
      damId: dam.damId,
      tank: dam.tank,
      fodertype: dam.fodertype,
      tempC: dam.tempC,
      antalStk: dam.antalStk,
      biomasseKg: dam.biomasseKg,
      gnsVaegtGr: dam.gnsVaegtGr,
      pilleMm: dam.pilleMm,
      besked: null,
      dage: [{
        dato,
        biomasseKg: dam.biomasseKg,
        gnsVaegtGr: dam.gnsVaegtGr ?? 0,
        foderKg: dam.foreslaaetKg ?? dam.fodretKg,
        pilleMm: dam.pilleMm,
        fodretKg: dam.foreslaaetKg !== null && dam.foreslaaetKg !== dam.fodretKg ? dam.fodretKg : undefined,
        note: dam.note ?? undefined,
      }],
    })),
  }
}

export function TidligereSedlerPage({ farmName, onBack }: Props) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [dato, setDato] = useState<string | null>(null)
  const [udskriv, setUdskriv] = useState(false)

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })
    fetchTidligereSeddel(dato, request.signal)
      .then((seddel) => setState({ kind: 'loaded', seddel }))
      .catch((error: unknown) => {
        if (request.signal.aborted) return
        const message = error instanceof ValidationError
          ? Object.values(error.errors)[0]?.[0] ?? error.message
          : error instanceof Error ? error.message : 'Ukendt fejl'
        setState({ kind: 'error', message })
      })
    return () => request.abort()
  }, [dato])

  if (udskriv && state.kind === 'loaded' && state.seddel.dato) {
    return (
      <FoderseddelPreview ark={somArk(state.seddel, state.seddel.dato)} farmName={farmName}
        titel="Udskriv tidligere foderseddel" onClose={() => setUdskriv(false)} />
    )
  }

  const seddel = state.kind === 'loaded' ? state.seddel : null
  const vist = seddel?.dato ?? null

  return (
    <>
      <div className="pond-actions">
        <button type="button" onClick={onBack}>← Tilbage til damme</button>
        <button type="button" className="primary" onClick={() => setUdskriv(true)} disabled={!vist}>
          Udskriv…
        </button>
      </div>

      <h2>Tidligere fodersedler</h2>

      {state.kind === 'loading' && <p role="status">Henter…</p>}
      {state.kind === 'error' && (
        <p role="alert">
          {state.message}{' '}
          <button type="button" onClick={() => setDato(null)}>Vis sidste registrerede dag</button>
        </p>
      )}

      {seddel && !vist && (
        <p>Der er ikke registreret nogen fodring endnu. Når en dag er registreret under "Registrer fodring", kan dens foderseddel ses her.</p>
      )}

      {seddel && vist && seddel.foerste && seddel.sidste && (
        <>
          <div className="ark-indstilling">
            <button type="button" onClick={() => setDato(flyt(vist, -1))} disabled={vist <= seddel.foerste}>
              ← Dagen før
            </button>
            <input type="date" className="dato" value={vist} min={seddel.foerste} max={seddel.sidste}
              onChange={(e) => e.target.value && setDato(e.target.value)} aria-label="Dato" />
            <button type="button" onClick={() => setDato(flyt(vist, 1))} disabled={vist >= seddel.sidste}>
              Dagen efter →
            </button>
            <small>
              Registrerede dage: {langDato.format(tilDato(seddel.foerste))} – {langDato.format(tilDato(seddel.sidste))}.
              Tallene er dammenes tal om morgenen, før dagens døde og tilvækst.
            </small>
          </div>

          <h3>{langDato.format(tilDato(vist))}</h3>

          {seddel.damme.length === 0 ? (
            <p>Der var ingen damme med fisk denne dag.</p>
          ) : (
            <div className="table-scroll">
              <table className="fodring">
                <thead>
                  <tr>
                    <th scope="col">Dam</th>
                    <th scope="col" className="num">Antal</th>
                    <th scope="col" className="num">Kg</th>
                    <th scope="col" className="num">G/stk</th>
                    <th scope="col">Fodertype</th>
                    <th scope="col" className="num">Pille</th>
                    <th scope="col" className="num">Temp.</th>
                    <th scope="col" className="num">Sedlen (kg)</th>
                    <th scope="col" className="num">Fodret (kg)</th>
                    <th scope="col" className="num">Døde stk</th>
                    <th scope="col" className="num">Døde kg</th>
                    <th scope="col">Note</th>
                  </tr>
                </thead>
                <tbody>
                  {seddel.damme.map((dam) => {
                    const doede = seddel.doede.find((d) => d.damId === dam.damId)
                    return (
                      <tr key={dam.damId}>
                        <th scope="row">{dam.tank ?? `#${dam.damId}`}</th>
                        <td className="num">{whole.format(dam.antalStk)}</td>
                        <td className="num">{number.format(dam.biomasseKg)}</td>
                        <td className="num">{dam.gnsVaegtGr === null ? '–' : number.format(dam.gnsVaegtGr)}</td>
                        <td>{dam.fodertype ?? '–'}</td>
                        <td className="num">{dam.pilleMm === null ? '–' : `${number.format(dam.pilleMm)} mm`}</td>
                        <td className="num">{dam.tempC === null ? '–' : `${number.format(dam.tempC)} °C`}</td>
                        <td className="num">{dam.foreslaaetKg === null ? '–' : kg.format(dam.foreslaaetKg)}</td>
                        <td className="num"><strong>{kg.format(dam.fodretKg)}</strong></td>
                        <td className="num">{doede ? whole.format(doede.antalStk) : '–'}</td>
                        <td className="num">{doede ? doedeKg.format(doede.biomasseKg) : '–'}</td>
                        <td className="note">{dam.note ?? ''}</td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </>
  )
}
