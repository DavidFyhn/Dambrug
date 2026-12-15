import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { proevevejning, ValidationError, type Dam, type ProevevejningResultat } from '../api/damme'

type Props = {
  dam: Dam
  /** Called when the weighing is saved, so the table can show the new biomass. The dialog stays open with the feedback. */
  onWeighed: (dam: Dam) => void
  onClose: () => void
}

type Field = 'dato' | 'antalStk' | 'biomasseKg' | 'note'
type Errors = Partial<Record<Field, string>>

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
const pct = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1, signDisplay: 'exceptZero' })
const date = new Intl.DateTimeFormat('da-DK', { dateStyle: 'short' })

function today() {
  return new Date().toLocaleDateString('sv-SE')
}

function positive(value: string) {
  if (value.trim() === '') return null
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : null
}

export function ProevevejningDialog({ dam, onWeighed, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const fisk = dam.fishAmount ?? 0
  const foerKg = dam.biomassKg ?? 0
  const beregnet = dam.avgWeightGr

  const [dato, setDato] = useState(today)
  const [antal, setAntal] = useState('')
  const [kg, setKg] = useState('')
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [resultat, setResultat] = useState<ProevevejningResultat | null>(null)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  // Preview, worked out as the server will: biomass = fish count × the sample's average weight.
  const antalTal = positive(antal)
  const kgTal = positive(kg)
  const maalt = antalTal !== null && kgTal !== null ? (kgTal * 1000) / antalTal : null
  const efterKg = maalt !== null ? Math.round(fisk * maalt) / 1000 : null
  const afvigelse = maalt !== null && beregnet ? ((maalt - beregnet) / beregnet) * 100 : null

  async function submit(event: FormEvent) {
    event.preventDefault()
    const formErrors: Errors = {}
    if (dato === '') formErrors.dato = 'Dato skal udfyldes.'
    if (antal.trim() === '') formErrors.antalStk = 'Skal udfyldes.'
    if (kg.trim() === '') formErrors.biomasseKg = 'Skal udfyldes.'
    setErrors(formErrors)
    setMessage(null)
    if (Object.keys(formErrors).length > 0) return

    setSaving(true)
    try {
      const result = await proevevejning(dam.id, {
        dato,
        antalStk: Number(antal),
        biomasseKg: Number(kg),
        note: note.trim() === '' ? null : note,
      })
      setResultat(result)
      onWeighed(result.dam)
    } catch (error) {
      if (error instanceof ValidationError) {
        setErrors(Object.fromEntries(Object.entries(error.errors).map(([key, messages]) => [key, messages[0]])))
        setMessage(error.message)
      } else {
        setMessage(error instanceof Error ? error.message : 'Ukendt fejl')
      }
    } finally {
      setSaving(false)
    }
  }

  const field = (name: Field, label: string, input: ReactNode, hint?: string) => (
    <label className="field">
      <span>{label}</span>
      {input}
      {errors[name] ? <small className="field-error">{errors[name]}</small> : hint && <small>{hint}</small>}
    </label>
  )

  const navn = dam.tank ?? `#${dam.id}`

  return (
    <dialog ref={dialog} onClose={onClose} onCancel={(event) => {
      if (saving) event.preventDefault()
    }} aria-labelledby="vejning-title">
      {resultat ? (
        <Feedback resultat={resultat} navn={navn} onClose={() => dialog.current?.close()} />
      ) : (
        <form onSubmit={submit} noValidate>
          <h2 id="vejning-title">Prøvevejning i dam {navn}</h2>

          {fisk === 0 ? (
            <p>Dammen er tom. Der er ingen fisk at veje.</p>
          ) : (
            <>
              <p>
                Vej et antal fisk fra dammen. Dammens biomasse bliver sat til {whole.format(fisk)} fisk × prøvens
                gennemsnitsvægt.
              </p>
              <div className="fields">
                {field('dato', 'Dato',
                  <input type="date" value={dato} max={today()} onChange={(e) => setDato(e.target.value)} required />)}
                {field('antalStk', 'Antal fisk i prøven',
                  <input type="number" inputMode="numeric" min={1} max={fisk} step={1} value={antal}
                    onChange={(e) => setAntal(e.target.value)} />)}
                {field('biomasseKg', 'Prøvens vægt (kg)',
                  <input type="number" inputMode="decimal" min={0} step={0.001} value={kg}
                    onChange={(e) => setKg(e.target.value)} />,
                  maalt !== null ? `= ${number.format(maalt)} g pr. fisk` : undefined)}
                {field('note', 'Note', <input value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} />)}
              </div>

              <p className="summary" aria-live="polite">
                Beregnet nu: <strong>{beregnet === null ? '–' : `${number.format(beregnet)} g`}</strong> pr. fisk,
                {' '}{number.format(foerKg)} kg i alt.
                {maalt !== null && efterKg !== null && (
                  <>
                    <br />Målt: <strong>{number.format(maalt)} g</strong>
                    {afvigelse !== null && <> ({pct.format(afvigelse)} %)</>}.
                    {' '}Biomassen bliver <strong>{number.format(efterKg)} kg</strong>.
                  </>
                )}
              </p>
            </>
          )}

          {message && <p role="alert">{message}</p>}

          <div className="actions">
            <button type="button" className="danger" onClick={() => dialog.current?.close()} disabled={saving}>Annuller</button>
            {fisk > 0 && (
              <button type="submit" className="primary" disabled={saving}>{saving ? 'Gemmer…' : 'Gem vejning'}</button>
            )}
          </div>
        </form>
      )}
    </dialog>
  )
}

function Feedback({ resultat, navn, onClose }: { resultat: ProevevejningResultat; navn: string; onClose: () => void }) {
  const r = resultat
  const stor = r.afvigelsePct !== null && Math.abs(r.afvigelsePct) >= 25

  return (
    <div>
      <h2 id="vejning-title">Prøvevejning gemt for dam {navn}</h2>
      <p className={stor ? 'rettelse' : 'summary'} role="status">{r.besked}</p>

      <dl className="feedback">
        <dt>Målt gns. vægt</dt>
        <dd>{number.format(r.maaltGnsVaegtGr)} g</dd>
        <dt>Beregnet før</dt>
        <dd>{r.beregnetGnsVaegtGr === null ? '–' : `${number.format(r.beregnetGnsVaegtGr)} g`}</dd>
        <dt>Afvigelse</dt>
        <dd>{r.afvigelsePct === null ? '–' : `${pct.format(r.afvigelsePct)} %`}</dd>
        <dt>Biomasse</dt>
        <dd>{number.format(r.foerBiomasseKg)} kg → {number.format(r.efterBiomasseKg)} kg</dd>
        {r.forrigeDato && r.dage !== null && (
          <>
            <dt>Siden sidste prøvevejning</dt>
            <dd>
              {date.format(new Date(`${r.forrigeDato}T00:00:00`))} ({whole.format(r.dage)} dage):
              {' '}{number.format(r.forrigeGnsVaegtGr ?? 0)} g → {number.format(r.maaltGnsVaegtGr)} g
            </dd>
            <dt>Tilvækst</dt>
            <dd>{number.format(r.tilvaekstGrPrDag ?? 0)} g pr. fisk pr. dag</dd>
            <dt><abbr title="Specifik vækstrate: (ln W2 − ln W1) ÷ dage × 100">SGR</abbr></dt>
            <dd>{number.format(r.sgrPctPrDag ?? 0)} % pr. dag</dd>
          </>
        )}
        <dt>Nyt foderforslag</dt>
        <dd>
          {r.dam.forslagBesked
            ?? (r.dam.foderForslagKg === null ? '–' : `${number.format(r.dam.foderForslagKg)} kg pr. dag`)}
        </dd>
      </dl>

      <div className="actions">
        <button type="button" onClick={onClose}>Luk</button>
      </div>
    </div>
  )
}
