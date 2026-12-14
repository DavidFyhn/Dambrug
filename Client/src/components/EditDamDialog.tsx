import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { createDam, updateDam, ValidationError, type Dam, type Foder, type UpdateDam } from '../api/damme'

type Props = {
  dam: Dam | null
  foder: Foder[]
  onSaved: (dam: Dam) => void
  onClose: () => void
}

type Form = {
  tank: string
  status: string
  fishAmount: string
  biomassKg: string
  tempC: string
  feedFedKg: string
  foderId: string
  feeder: string
  pipe: string
  note: string
}

type Errors = Partial<Record<keyof Form, string>>

const text = (value: string | null) => value ?? ''
const num = (value: number | null) => (value === null ? '' : String(value))
const weight = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1 })

function toForm(dam: Dam | null): Form {
  if (dam === null) {
    return { tank: '', status: 'active', fishAmount: '0', biomassKg: '0',
      tempC: '', feedFedKg: '0', foderId: '', feeder: '', pipe: '', note: '' }
  }

  return {
    tank: text(dam.tank),
    status: text(dam.status),
    fishAmount: num(dam.fishAmount),
    biomassKg: num(dam.biomassKg),
    tempC: num(dam.tempC),
    feedFedKg: num(dam.feedFedKg),
    foderId: num(dam.foderId),
    feeder: text(dam.feeder),
    pipe: text(dam.pipe),
    note: '',
  }
}

/** True when the form changes the pond's fish count or biomass, which the server records as a rettelse. */
function rettesFisk(dam: Dam | null, form: Form) {
  const changed = (value: string, before: number | null) =>
    value.trim() !== '' && Number(value) !== (before ?? 0)
  return changed(form.fishAmount, dam?.fishAmount ?? null) || changed(form.biomassKg, dam?.biomassKg ?? null)
}

/** Checks that required numbers are filled in, then builds the request. The server checks the business rules. */
function toRequest(form: Form, rettelse: boolean): { request?: UpdateDam; errors: Errors } {
  const errors: Errors = {}
  const required = (field: 'fishAmount' | 'biomassKg' | 'feedFedKg') => {
    if (form[field].trim() === '') {
      errors[field] = 'Skal udfyldes.'
      return 0
    }
    return Number(form[field])
  }

  const request: UpdateDam = {
    tank: form.tank,
    status: form.status,
    fishAmount: required('fishAmount'),
    biomassKg: required('biomassKg'),
    feedFedKg: required('feedFedKg'),
    tempC: form.tempC.trim() === '' ? null : Number(form.tempC),
    foderId: form.foderId === '' ? null : Number(form.foderId),
    feeder: form.feeder,
    pipe: form.pipe,
    note: rettelse ? form.note : null,
  }

  return Object.keys(errors).length > 0 ? { errors } : { request, errors }
}

export function EditDamDialog({ dam, foder, onSaved, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [form, setForm] = useState<Form>(() => toForm(dam))
  const [errors, setErrors] = useState<Errors>({})
  const [message, setMessage] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  const set = (field: keyof Form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [field]: event.target.value }))

  const fish = Number(form.fishAmount)
  const biomass = Number(form.biomassKg)
  const rettelse = rettesFisk(dam, form)
  const avgWeight = fish > 0 && form.biomassKg.trim() !== '' ? weight.format((biomass * 1000) / fish) : '–'

  async function submit(event: FormEvent) {
    event.preventDefault()
    const { request, errors: formErrors } = toRequest(form, rettelse)
    setErrors(formErrors)
    setMessage(null)
    if (!request) return

    setSaving(true)
    try {
      onSaved(await (dam === null ? createDam(request) : updateDam(dam.id, request)))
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

  const field = (name: keyof Form, label: string, input: ReactNode) => (
    <label className="field">
      <span>{label}</span>
      {input}
      {errors[name] && <small className="field-error">{errors[name]}</small>}
    </label>
  )

  return (
    <dialog ref={dialog} onClose={onClose} onCancel={(event) => {
      if (saving) event.preventDefault()
    }} aria-labelledby="dam-dialog-title">
      <form onSubmit={submit} noValidate>
        <h2 id="dam-dialog-title">{dam === null ? 'Tilføj dam' : `Rediger dam ${dam.tank ?? dam.id}`}</h2>

        <div className="fields">
          {field('tank', 'Tank', <input value={form.tank} onChange={set('tank')} required />)}
          {field('status', 'Status', <input value={form.status} onChange={set('status')} required />)}
          {field('fishAmount', 'Antal fisk',
            <input type="number" inputMode="numeric" min={0} step={1} value={form.fishAmount} onChange={set('fishAmount')} />)}
          {field('biomassKg', 'Biomasse (kg)',
            <input type="number" inputMode="decimal" min={0} step={0.001} value={form.biomassKg} onChange={set('biomassKg')} />)}
          <div className="field">
            <span>Gns. vægt (g)</span>
            <output>{avgWeight}</output>
            <small>Beregnes ud fra biomasse og antal fisk.</small>
          </div>
          {field('tempC', 'Temp. (°C)',
            <input type="number" inputMode="decimal" step={0.01} value={form.tempC} onChange={set('tempC')} />)}
          {field('feedFedKg', 'Fodret (kg)',
            <input type="number" inputMode="decimal" min={0} step={0.001} value={form.feedFedKg} onChange={set('feedFedKg')} />)}
          {field('foderId', 'Fodertype',
            <select value={form.foderId} onChange={set('foderId')}>
              <option value="">Ingen</option>
              {foder.map((f) => (
                <option key={f.id} value={f.id}>{f.fodertype}</option>
              ))}
            </select>)}
          {field('feeder', 'Feeder', <input value={form.feeder} onChange={set('feeder')} />)}
          {field('pipe', 'Pipe', <input value={form.pipe} onChange={set('pipe')} />)}
        </div>

        {rettelse && (
          <div className="rettelse">
            <p>
              Ændringen af antal fisk eller biomasse gemmes som en <strong>rettelse</strong> i dammens historik.
              Brug i stedet Tilføj, Fjern eller Flyt fisk ved indkøb, klækning, død, salg og flytning.
            </p>
            {field('note', 'Årsag til rettelse',
              <input value={form.note} onChange={set('note')} maxLength={500}
                placeholder="F.eks. optalt ved sortering" />)}
          </div>
        )}

        {message && <p role="alert">{message}</p>}

        <div className="actions">
          <button type="button" className="danger" onClick={() => dialog.current?.close()} disabled={saving}>Annuller</button>
          <button type="submit" className={dam === null ? 'add' : 'primary'} disabled={saving}>{saving ? 'Gemmer…' : 'Gem'}</button>
        </div>
      </form>
    </dialog>
  )
}
