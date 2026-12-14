import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { tilfoejFisk, ValidationError, type Dam, type Fiskeart, type HaendelseType } from '../api/damme'

type Props = {
  dam: Dam
  fiskearter: Fiskeart[]
  onSaved: (dam: Dam) => void
  onClose: () => void
}

type Kender = 'antal' | 'kg'
type Field = 'type' | 'dato' | 'fiskeartId' | 'antalStk' | 'gnsVaegtGr' | 'biomasseKg' | 'note'
type Errors = Partial<Record<Field, string>>

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })

/** Today as YYYY-MM-DD in the user's own time zone. */
function today() {
  return new Date().toLocaleDateString('sv-SE')
}

/** A positive number from an input, or null if it is empty or not a positive number. */
function positive(value: string) {
  if (value.trim() === '') return null
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : null
}

export function TilfoejFiskDialog({ dam, fiskearter, onSaved, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const harFisk = (dam.fishAmount ?? 0) > 0 && dam.fiskeartId !== null
  const [type, setType] = useState<HaendelseType>('indkoeb')
  const [dato, setDato] = useState(today)
  const [fiskeartId, setFiskeartId] = useState(String(harFisk ? dam.fiskeartId : (fiskearter[0]?.id ?? '')))
  const [kender, setKender] = useState<Kender>('antal')
  const [antal, setAntal] = useState('')
  const [gns, setGns] = useState('')
  const [kg, setKg] = useState('')
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  // Work out the number the user did not type, as the server will.
  const gnsTal = positive(gns)
  const antalTal = kender === 'antal' ? positive(antal) : null
  const kgTal = kender === 'kg' ? positive(kg) : null
  const beregnetKg = antalTal !== null && gnsTal !== null ? Math.round(antalTal * gnsTal) / 1000 : null
  const beregnetAntal = kgTal !== null && gnsTal !== null ? Math.round((kgTal * 1000) / gnsTal) : null
  const nyeAntal = kender === 'antal' ? antalTal : beregnetAntal
  const nyeKg = kender === 'antal' ? beregnetKg : kgTal

  const efterAntal = nyeAntal === null ? null : (dam.fishAmount ?? 0) + nyeAntal
  const efterKg = nyeKg === null ? null : (dam.biomassKg ?? 0) + nyeKg
  const efterGns = efterAntal && efterKg !== null ? (efterKg * 1000) / efterAntal : null

  async function submit(event: FormEvent) {
    event.preventDefault()
    const formErrors: Errors = {}
    if (dato === '') formErrors.dato = 'Dato skal udfyldes.'
    if (fiskeartId === '') formErrors.fiskeartId = 'Vælg en fiskeart.'
    if (gns.trim() === '') formErrors.gnsVaegtGr = 'Skal udfyldes.'
    if (kender === 'antal' && antal.trim() === '') formErrors.antalStk = 'Skal udfyldes.'
    if (kender === 'kg' && kg.trim() === '') formErrors.biomasseKg = 'Skal udfyldes.'
    setErrors(formErrors)
    setMessage(null)
    if (Object.keys(formErrors).length > 0) return

    setSaving(true)
    try {
      onSaved(await tilfoejFisk(dam.id, {
        type,
        dato,
        fiskeartId: Number(fiskeartId),
        gnsVaegtGr: Number(gns),
        antalStk: kender === 'antal' ? Number(antal) : null,
        biomasseKg: kender === 'kg' ? Number(kg) : null,
        note: note.trim() === '' ? null : note,
      }))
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

  return (
    <dialog ref={dialog} onClose={onClose} onCancel={(event) => {
      if (saving) event.preventDefault()
    }} aria-labelledby="fisk-dialog-title">
      <form onSubmit={submit} noValidate>
        <h2 id="fisk-dialog-title">Tilføj fisk til dam {dam.tank ?? dam.id}</h2>

        <fieldset className="choice">
          <legend>Hvor kommer fiskene fra?</legend>
          <label><input type="radio" name="type" checked={type === 'indkoeb'} onChange={() => setType('indkoeb')} /> Indkøb</label>
          <label><input type="radio" name="type" checked={type === 'klaekning'} onChange={() => setType('klaekning')} /> Klækning</label>
          {errors.type && <small className="field-error">{errors.type}</small>}
        </fieldset>

        <div className="fields">
          {field('dato', 'Dato',
            <input type="date" value={dato} max={today()} onChange={(e) => setDato(e.target.value)} required />)}
          {field('fiskeartId', 'Fiskeart',
            <select value={fiskeartId} onChange={(e) => setFiskeartId(e.target.value)} disabled={harFisk}>
              {fiskearter.map((art) => <option key={art.id} value={art.id}>{art.navn}</option>)}
            </select>,
            harFisk ? `Dammen har allerede ${dam.fiskeart}. En dam kan kun have én art.` : undefined)}
        </div>

        <fieldset className="choice">
          <legend>Hvad kender du?</legend>
          <label><input type="radio" name="kender" checked={kender === 'antal'} onChange={() => setKender('antal')} /> Antal stk.</label>
          <label><input type="radio" name="kender" checked={kender === 'kg'} onChange={() => setKender('kg')} /> Samlet vægt</label>
        </fieldset>

        <div className="fields">
          {field('gnsVaegtGr', 'Gns. vægt pr. fisk (g)',
            <input type="number" inputMode="decimal" min={0} step={0.01} value={gns} onChange={(e) => setGns(e.target.value)} />)}
          {kender === 'antal'
            ? field('antalStk', 'Antal stk.',
                <input type="number" inputMode="numeric" min={1} step={1} value={antal} onChange={(e) => setAntal(e.target.value)} />,
                beregnetKg !== null ? `= ${number.format(beregnetKg)} kg i alt` : undefined)
            : field('biomasseKg', 'Samlet vægt (kg)',
                <input type="number" inputMode="decimal" min={0} step={0.001} value={kg} onChange={(e) => setKg(e.target.value)} />,
                beregnetAntal !== null ? `= ${whole.format(beregnetAntal)} stk.` : undefined)}
          {field('note', 'Note',
            <input value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} placeholder="F.eks. leverandør eller batch" />)}
        </div>

        <p className="summary" aria-live="polite">
          Dammen har nu {whole.format(dam.fishAmount ?? 0)} stk. og {number.format(dam.biomassKg ?? 0)} kg.
          {efterAntal !== null && efterKg !== null && (
            <> Efter: <strong>{whole.format(efterAntal)} stk.</strong>, <strong>{number.format(efterKg)} kg</strong>
              {efterGns !== null && <>, gns. {number.format(efterGns)} g</>}.</>
          )}
        </p>

        {message && <p role="alert">{message}</p>}

        <div className="actions">
          <button type="button" className="danger" onClick={() => dialog.current?.close()} disabled={saving}>Annuller</button>
          <button type="submit" className="primary" disabled={saving}>{saving ? 'Gemmer…' : 'Gem'}</button>
        </div>
      </form>
    </dialog>
  )
}
