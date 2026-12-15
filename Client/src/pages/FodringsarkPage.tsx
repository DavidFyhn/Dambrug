import { useEffect, useState, type FormEvent } from 'react'
import { fetchFodringsark, saetFodringsarkDage, type Fodringsark, type FodringsarkDam } from '../api/fodringsark'
import { ValidationError } from '../api/damme'
import { FoderseddelPreview } from '../components/FoderseddelPreview'

type Props = {
  farmName: string
  onBack: () => void
}

type State =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; ark: Fodringsark }

const kg = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1 })
const dagNavn = new Intl.DateTimeFormat('da-DK', { weekday: 'short' })
const kortDato = new Intl.DateTimeFormat('da-DK', { day: 'numeric', month: 'numeric' })
const langDato = new Intl.DateTimeFormat('da-DK', { dateStyle: 'long' })

const tilDato = (value: string) => new Date(`${value}T00:00:00`)

/** All dates from fra to til, as yyyy-mm-dd. */
function datoer(ark: Fodringsark) {
  const start = tilDato(ark.fra)
  return Array.from({ length: ark.dage }, (_, i) => {
    const d = new Date(start)
    d.setDate(start.getDate() + i)
    return d.toLocaleDateString('sv-SE')
  })
}

/** "3" if the pellet size stays the same through the sheet, "3 → 4" if it changes. */
function piller(dam: FodringsarkDam) {
  const sizes = [...new Set([...dam.dage.map((d) => d.pilleMm), dam.dage.length === 0 ? dam.pilleMm : null]
    .filter((p): p is number => p !== null))]
  return sizes.length === 0 ? '–' : sizes.map((p) => number.format(p)).join(' → ')
}

export function FodringsarkPage({ farmName, onBack }: Props) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [reload, setReload] = useState(0)
  const [dage, setDage] = useState('')
  const [dageFejl, setDageFejl] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [udskriv, setUdskriv] = useState(false)

  useEffect(() => {
    const request = new AbortController()
    setState({ kind: 'loading' })
    fetchFodringsark(request.signal)
      .then((ark) => {
        setState({ kind: 'loaded', ark })
        setDage(String(ark.dage))
      })
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Ukendt fejl' })
        }
      })
    return () => request.abort()
  }, [reload])

  async function gemDage(event: FormEvent) {
    event.preventDefault()
    const value = Number(dage)
    if (!Number.isInteger(value) || value < 1 || value > 31) {
      setDageFejl('Vælg mellem 1 og 31 dage.')
      return
    }

    setSaving(true)
    setDageFejl(null)
    try {
      await saetFodringsarkDage(value)
      setReload((current) => current + 1)
    } catch (error) {
      setDageFejl(error instanceof ValidationError
        ? Object.values(error.errors)[0]?.[0] ?? error.message
        : error instanceof Error ? error.message : 'Ukendt fejl')
    } finally {
      setSaving(false)
    }
  }

  if (udskriv && state.kind === 'loaded') {
    return <FoderseddelPreview ark={state.ark} farmName={farmName} onClose={() => setUdskriv(false)} />
  }

  return (
    <>
      <div className="pond-actions">
        <button type="button" onClick={onBack}>← Tilbage til damme</button>
        <button type="button" className="primary" onClick={() => setUdskriv(true)} disabled={state.kind !== 'loaded'}>
          Udskriv…
        </button>
      </div>

      {state.kind === 'loading' && <p role="status">Regner fodringsarket ud…</p>}
      {state.kind === 'error' && <p role="alert">{state.message}</p>}

      {state.kind === 'loaded' && (
        <>
          <form className="ark-indstilling" onSubmit={gemDage} noValidate>
            <label>
              Nyt fodringsark hver{' '}
              <input type="number" inputMode="numeric" min={1} max={31} step={1} value={dage}
                onChange={(e) => setDage(e.target.value)} aria-describedby="ark-dage-hjaelp" />
              {' '}{Number(dage) === 1 ? 'dag' : 'dage'}
            </label>
            <button type="submit" className="primary" disabled={saving || dage === String(state.ark.dage)}>
              {saving ? 'Gemmer…' : 'Gem'}
            </button>
            {dageFejl && <small className="field-error" role="alert">{dageFejl}</small>}
            <small id="ark-dage-hjaelp">
              Arket dækker {state.ark.dage} {state.ark.dage === 1 ? 'dag' : 'dage'} fra i dag og regnes ud fra dammenes
              nuværende tal, så det følger prøvevejninger og ændringer.
            </small>
          </form>

          <Ark ark={state.ark} />
        </>
      )}
    </>
  )
}

function Ark({ ark: helt }: { ark: Fodringsark }) {
  // Empty ponds are only on the printed sheet, as lines to write on.
  const ark = { ...helt, damme: helt.damme.filter((dam) => dam.antalStk > 0) }
  const dates = datoer(ark)
  const foderPaa = (dam: FodringsarkDam, dato: string) => dam.dage.find((d) => d.dato === dato)?.foderKg ?? null
  const totalDag = dates.map((dato) => ark.damme.reduce((sum, dam) => sum + (foderPaa(dam, dato) ?? 0), 0))
  const total = totalDag.reduce((sum, value) => sum + value, 0)

  return (
    <section aria-labelledby="ark-title">
      <h2 id="ark-title">
        Fodringsark {langDato.format(tilDato(ark.fra))}
        {ark.dage > 1 && <> – {langDato.format(tilDato(ark.til))}</>}
      </h2>

      {ark.damme.length === 0 ? (
        <p>Der er ingen damme med fisk.</p>
      ) : (
        <div className="table-scroll">
          <table className="fodringsark">
            <caption className="visually-hidden">Foder i kg pr. dag for hver dam ved 100 % vækst</caption>
            <thead>
              <tr>
                <th scope="col">Dam</th>
                <th scope="col">Fodertype</th>
                <th scope="col" className="num">Temp.</th>
                <th scope="col" className="num">Antal</th>
                <th scope="col" className="num">Gns. vægt (g)</th>
                <th scope="col" className="num">Pille (mm)</th>
                {dates.map((dato) => (
                  <th key={dato} scope="col" className="num">
                    {dagNavn.format(tilDato(dato))}<br />{kortDato.format(tilDato(dato))}
                  </th>
                ))}
                <th scope="col" className="num">I alt (kg)</th>
              </tr>
            </thead>
            <tbody>
              {ark.damme.map((dam) => {
                const sum = dam.dage.reduce((s, d) => s + d.foderKg, 0)
                const first = dam.dage[0]
                const last = dam.dage.at(-1)
                return (
                  <tr key={dam.damId}>
                    <th scope="row">{dam.tank ?? `#${dam.damId}`}</th>
                    <td>{dam.fodertype ?? '–'}</td>
                    <td className="num">{dam.tempC === null ? '–' : `${number.format(dam.tempC)} °C`}</td>
                    <td className="num">{dam.antalStk.toLocaleString('da-DK')}</td>
                    <td className="num">
                      {first && last
                        ? `${number.format(first.gnsVaegtGr)} → ${number.format(last.gnsVaegtGr)}`
                        : dam.gnsVaegtGr === null ? '–' : number.format(dam.gnsVaegtGr)}
                    </td>
                    <td className="num">{piller(dam)}</td>
                    {dam.dage.length === 0 ? (
                      <td colSpan={dates.length + 1} className="note">{dam.besked}</td>
                    ) : (
                      <>
                        {dates.map((dato) => {
                          const value = foderPaa(dam, dato)
                          return <td key={dato} className="num">{value === null ? '–' : kg.format(value)}</td>
                        })}
                        <td className="num"><strong>{kg.format(sum)}</strong></td>
                      </>
                    )}
                  </tr>
                )
              })}
            </tbody>
            <tfoot>
              <tr>
                <th scope="row" colSpan={6}>I alt (kg)</th>
                {totalDag.map((value, i) => <td key={dates[i]} className="num">{kg.format(value)}</td>)}
                <td className="num"><strong>{kg.format(total)}</strong></td>
              </tr>
            </tfoot>
          </table>
        </div>
      )}

      {ark.damme.some((dam) => dam.dage.length > 0 && dam.besked) && (
        <ul className="ark-noter">
          {ark.damme.filter((dam) => dam.dage.length > 0 && dam.besked).map((dam) => (
            <li key={dam.damId}><strong>{dam.tank ?? `#${dam.damId}`}:</strong> {dam.besked}</li>
          ))}
        </ul>
      )}
    </section>
  )
}
