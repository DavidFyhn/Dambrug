import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { fjernFisk, flytFisk, ValidationError, type Dam, type FjernType } from '../api/damme'

type Props = {
  /** "fjern" takes fish out of the pond; "flyt" moves them to another pond. */
  mode: 'fjern' | 'flyt'
  dam: Dam
  /** All ponds on the dambrug, for choosing where to move fish to. */
  damme: Dam[]
  onSaved: (damme: Dam[]) => void
  onClose: () => void
}

type Kender = 'antal' | 'kg' | 'begge'
type Field = 'type' | 'tilDamId' | 'dato' | 'antalStk' | 'biomasseKg' | 'note'
type Errors = Partial<Record<Field, string>>

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })

const aarsager: { value: FjernType; label: string }[] = [
  { value: 'doed', label: 'Død' },
  { value: 'salg', label: 'Salg' },
  { value: 'fejlberegning', label: 'Fejlberegning' },
]

function today() {
  return new Date().toLocaleDateString('sv-SE')
}

function positive(value: string) {
  if (value.trim() === '') return null
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : null
}

function navn(dam: Dam) {
  return dam.tank ?? `#${dam.id}`
}

/** Can fish of the given species go into this pond? Empty ponds and ponds without a species take anything. */
function kanModtage(dam: Dam, fiskeartId: number | null) {
  return (dam.fishAmount ?? 0) === 0 || dam.fiskeartId === null || fiskeartId === null || dam.fiskeartId === fiskeartId
}

export function FjernFlytDialog({ mode, dam, damme, onSaved, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const fisk = dam.fishAmount ?? 0
  const vaegt = dam.biomassKg ?? 0
  const gns = dam.avgWeightGr ?? (fisk > 0 ? (vaegt * 1000) / fisk : 0)
  const andre = damme.filter((d) => d.id !== dam.id)

  const [type, setType] = useState<FjernType>('doed')
  const [tilDamId, setTilDamId] = useState(String(andre.find((d) => kanModtage(d, dam.fiskeartId))?.id ?? ''))
  const [dato, setDato] = useState(today)
  const [kender, setKender] = useState<Kender>('antal')
  const [antal, setAntal] = useState('')
  const [kg, setKg] = useState('')
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Errors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  // Work out the number the user did not type, as the server will: from the pond's average weight,
  // and every fish always takes all the weight.
  const antalTal = kender !== 'kg' ? positive(antal) : null
  const kgTal = kender !== 'antal' ? positive(kg) : null
  let udAntal: number | null = null
  let udKg: number | null = null
  if (kender === 'begge') {
    udAntal = antalTal
    udKg = kgTal
  } else if (kender === 'antal' && antalTal !== null) {
    udAntal = antalTal
    udKg = antalTal === fisk ? vaegt : Math.round(antalTal * gns) / 1000
  } else if (kender === 'kg' && kgTal !== null) {
    udKg = kgTal
    udAntal = kgTal === vaegt ? fisk : Math.round((kgTal * 1000) / gns)
  }

  const til = andre.find((d) => String(d.id) === tilDamId) ?? null
  const efter = udAntal !== null && udKg !== null
    ? { antal: fisk - udAntal, kg: udAntal === fisk ? 0 : vaegt - udKg }
    : null
  const tilEfter = mode === 'flyt' && til && udAntal !== null && udKg !== null
    ? { antal: (til.fishAmount ?? 0) + udAntal, kg: (til.biomassKg ?? 0) + udKg }
    : null

  function alle() {
    setKender('antal')
    setAntal(String(fisk))
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    const formErrors: Errors = {}
    if (dato === '') formErrors.dato = 'Dato skal udfyldes.'
    if (mode === 'flyt' && tilDamId === '') formErrors.tilDamId = 'Vælg hvilken dam fiskene skal flyttes til.'
    if (kender !== 'kg' && antal.trim() === '') formErrors.antalStk = 'Skal udfyldes.'
    if (kender !== 'antal' && kg.trim() === '') formErrors.biomasseKg = 'Skal udfyldes.'
    setErrors(formErrors)
    setMessage(null)
    if (Object.keys(formErrors).length > 0) return

    const amounts = {
      dato,
      antalStk: kender !== 'kg' ? Number(antal) : null,
      biomasseKg: kender !== 'antal' ? Number(kg) : null,
      note: note.trim() === '' ? null : note,
    }

    setSaving(true)
    try {
      if (mode === 'fjern') {
        onSaved([await fjernFisk(dam.id, { type, ...amounts })])
      } else {
        const result = await flytFisk(dam.id, { tilDamId: Number(tilDamId), ...amounts })
        onSaved([result.fra, result.til])
      }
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

  const titel = mode === 'fjern' ? `Fjern fisk fra dam ${navn(dam)}` : `Flyt fisk fra dam ${navn(dam)}`

  return (
    <dialog ref={dialog} onClose={onClose} onCancel={(event) => {
      if (saving) event.preventDefault()
    }} aria-labelledby="fjern-flyt-title">
      <form onSubmit={submit} noValidate>
        <h2 id="fjern-flyt-title">{titel}</h2>

        {fisk === 0 ? (
          <p>Dammen er tom. Der er ingen fisk at {mode === 'fjern' ? 'fjerne' : 'flytte'}.</p>
        ) : (
          <>
            {mode === 'fjern' ? (
              <fieldset className="choice">
                <legend>Årsag</legend>
                {aarsager.map((a) => (
                  <label key={a.value}>
                    <input type="radio" name="type" checked={type === a.value} onChange={() => setType(a.value)} /> {a.label}
                  </label>
                ))}
                {errors.type && <small className="field-error">{errors.type}</small>}
              </fieldset>
            ) : (
              <div className="fields">
                {field('tilDamId', 'Flyt til dam',
                  <select value={tilDamId} onChange={(e) => setTilDamId(e.target.value)}>
                    <option value="">Vælg dam</option>
                    {andre.map((d) => (
                      <option key={d.id} value={d.id} disabled={!kanModtage(d, dam.fiskeartId)}>
                        {navn(d)} – {(d.fishAmount ?? 0) === 0
                          ? 'tom'
                          : `${whole.format(d.fishAmount ?? 0)} stk.${d.fiskeart ? `, ${d.fiskeart}` : ''}`}
                      </option>
                    ))}
                  </select>,
                  andre.some((d) => !kanModtage(d, dam.fiskeartId)) ? 'Damme med en anden art kan ikke vælges.' : undefined)}
              </div>
            )}

            <div className="fields">
              {field('dato', 'Dato',
                <input type="date" value={dato} max={today()} onChange={(e) => setDato(e.target.value)} required />)}
            </div>

            <fieldset className="choice">
              <legend>Hvad kender du?</legend>
              <label><input type="radio" name="kender" checked={kender === 'antal'} onChange={() => setKender('antal')} /> Antal stk.</label>
              <label><input type="radio" name="kender" checked={kender === 'kg'} onChange={() => setKender('kg')} /> Vægt (kg)</label>
              <label><input type="radio" name="kender" checked={kender === 'begge'} onChange={() => setKender('begge')} /> Begge (f.eks. vejet ved salg)</label>
              <button type="button" className="link" onClick={alle}>Alle fisk ({whole.format(fisk)} stk.)</button>
            </fieldset>

            <div className="fields">
              {kender !== 'kg' && field('antalStk', 'Antal stk.',
                <input type="number" inputMode="numeric" min={1} max={fisk} step={1} value={antal} onChange={(e) => setAntal(e.target.value)} />,
                kender === 'antal' && udKg !== null ? `= ${number.format(udKg)} kg ved gns. ${number.format(gns)} g` : undefined)}
              {kender !== 'antal' && field('biomasseKg', 'Vægt (kg)',
                <input type="number" inputMode="decimal" min={0} step={0.001} value={kg} onChange={(e) => setKg(e.target.value)} />,
                kender === 'kg' && udAntal !== null ? `= ${whole.format(udAntal)} stk. ved gns. ${number.format(gns)} g` : undefined)}
              {field('note', 'Note', <input value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} />)}
            </div>

            <p className="summary" aria-live="polite">
              Dam {navn(dam)} har nu {whole.format(fisk)} stk. og {number.format(vaegt)} kg.
              {efter && <> Efter: <strong>{whole.format(efter.antal)} stk.</strong>, <strong>{number.format(efter.kg)} kg</strong>.</>}
              {til && tilEfter && (
                <><br />Dam {navn(til)} har nu {whole.format(til.fishAmount ?? 0)} stk. og {number.format(til.biomassKg ?? 0)} kg.
                  {' '}Efter: <strong>{whole.format(tilEfter.antal)} stk.</strong>, <strong>{number.format(tilEfter.kg)} kg</strong>.</>
              )}
            </p>
          </>
        )}

        {message && <p role="alert">{message}</p>}

        <div className="actions">
          <button type="button" className="danger" onClick={() => dialog.current?.close()} disabled={saving}>Annuller</button>
          {fisk > 0 && (
            <button type="submit" className="primary" disabled={saving}>
              {saving ? 'Gemmer…' : mode === 'fjern' ? 'Fjern fisk' : 'Flyt fisk'}
            </button>
          )}
        </div>
      </form>
    </dialog>
  )
}
