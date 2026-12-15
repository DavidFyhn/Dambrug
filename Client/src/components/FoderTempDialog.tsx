import { useEffect, useRef, useState, type FormEvent } from 'react'
import { saetFoderOgTemp, ValidationError, type Dam, type Foder } from '../api/damme'

type Props = {
  damme: Dam[]
  foder: Foder[]
  /** Called with all the dambrug's ponds after saving. */
  onSaved: (damme: Dam[]) => void
  onClose: () => void
}

type Field = 'damIds' | 'tempC' | 'foderId'
type Errors = Partial<Record<Field, string>>

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })

/** Sets temperature and/or feed type for the whole dambrug, or for the ponds the user leaves ticked. */
export function FoderTempDialog({ damme, foder, onSaved, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [tempC, setTempC] = useState('')
  const [foderId, setFoderId] = useState('')
  const [valgte, setValgte] = useState<Set<number>>(() => new Set(damme.map((d) => d.id)))
  const [errors, setErrors] = useState<Errors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  function vaelg(id: number, valgt: boolean) {
    setValgte((current) => {
      const next = new Set(current)
      if (valgt) next.add(id)
      else next.delete(id)
      return next
    })
  }

  const alle = valgte.size === damme.length

  async function submit(event: FormEvent) {
    event.preventDefault()
    const formErrors: Errors = {}
    if (valgte.size === 0) formErrors.damIds = 'Vælg mindst én dam.'
    if (tempC.trim() === '' && foderId === '') formErrors.tempC = 'Angiv en temperatur, en fodertype eller begge.'
    setErrors(formErrors)
    setMessage(null)
    if (Object.keys(formErrors).length > 0) return

    setSaving(true)
    try {
      onSaved(await saetFoderOgTemp({
        damIds: [...valgte],
        tempC: tempC.trim() === '' ? null : Number(tempC),
        foderId: foderId === '' ? null : Number(foderId),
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

  return (
    <dialog ref={dialog} onClose={onClose} onCancel={(event) => {
      if (saving) event.preventDefault()
    }} aria-labelledby="foder-temp-title">
      <form onSubmit={submit} noValidate>
        <h2 id="foder-temp-title">Foder og temperatur for dambruget</h2>
        <p>Felter, du lader stå tomme, bliver ikke ændret.</p>

        <div className="fields">
          <label className="field">
            <span>Temp. (°C)</span>
            <input type="number" inputMode="decimal" step={0.01} value={tempC} placeholder="Uændret"
              onChange={(e) => setTempC(e.target.value)} />
            {errors.tempC && <small className="field-error">{errors.tempC}</small>}
          </label>
          <label className="field">
            <span>Fodertype</span>
            <select value={foderId} onChange={(e) => setFoderId(e.target.value)}>
              <option value="">Uændret</option>
              {foder.map((f) => (
                <option key={f.id} value={f.id}>{f.fodertype}</option>
              ))}
            </select>
            {errors.foderId && <small className="field-error">{errors.foderId}</small>}
          </label>
        </div>

        <fieldset className="choice damme-valg">
          <legend>Gælder for</legend>
          <button type="button" className="link"
            onClick={() => setValgte(alle ? new Set() : new Set(damme.map((d) => d.id)))}>
            {alle ? 'Fravælg alle' : 'Vælg alle'}
          </button>
          {damme.map((d) => (
            <label key={d.id}>
              <input type="checkbox" checked={valgte.has(d.id)} onChange={(e) => vaelg(d.id, e.target.checked)} />
              {' '}{d.tank ?? `#${d.id}`}
              <small> – nu {d.tempC === null ? '–' : `${number.format(d.tempC)} °C`}, {d.fodertype ?? 'intet foder'}</small>
            </label>
          ))}
          {errors.damIds && <small className="field-error">{errors.damIds}</small>}
        </fieldset>

        {message && <p role="alert">{message}</p>}

        <div className="actions">
          <button type="button" className="danger" onClick={() => dialog.current?.close()} disabled={saving}>Annuller</button>
          <button type="submit" className="primary" disabled={saving}>
            {saving ? 'Gemmer…' : alle ? 'Gem for hele dambruget' : `Gem for ${valgte.size} ${valgte.size === 1 ? 'dam' : 'damme'}`}
          </button>
        </div>
      </form>
    </dialog>
  )
}
