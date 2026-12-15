import { useEffect, useRef, useState } from 'react'
import { fetchHaendelser, haendelseNavn, udTyper, type Dam, type Haendelse } from '../api/damme'

type Props = {
  dam: Dam
  onClose: () => void
}

type State =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; rows: Haendelse[] }

const number = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 2 })
const whole = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
const date = new Intl.DateTimeFormat('da-DK', { dateStyle: 'short' })

/**
 * "+500" or "−50" for fish in or out; "1.000 → 950" for a rettelse, which records before and after;
 * "20 (prøve)" for a prøvevejning, whose amounts are the weighed sample.
 */
function maengde(row: Haendelse, foer: number | null, efter: number, format: Intl.NumberFormat) {
  if (row.type === 'rettelse') return `${format.format(foer ?? 0)} → ${format.format(efter)}`
  if (row.type === 'proevevejning') return `${format.format(efter)} (prøve)`
  return `${udTyper.has(row.type) ? '−' : '+'}${format.format(efter)}`
}

export function HistorikDialog({ dam, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [state, setState] = useState<State>({ kind: 'loading' })

  useEffect(() => {
    dialog.current?.showModal()
    const request = new AbortController()
    fetchHaendelser(dam.id, request.signal)
      .then((rows) => setState({ kind: 'loaded', rows }))
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Ukendt fejl' })
        }
      })
    return () => request.abort()
  }, [dam.id])

  return (
    <dialog ref={dialog} onClose={onClose} aria-labelledby="historik-title" className="wide">
      <h2 id="historik-title">Historik for dam {dam.tank ?? dam.id}</h2>

      {state.kind === 'loading' && <p role="status">Henter historik…</p>}
      {state.kind === 'error' && <p role="alert">{state.message}</p>}
      {state.kind === 'loaded' && state.rows.length === 0 && <p>Der er ikke registreret noget for denne dam endnu.</p>}
      {state.kind === 'loaded' && state.rows.length > 0 && (
        <table>
          <thead>
            <tr>
              <th scope="col">Dato</th>
              <th scope="col">Hændelse</th>
              <th scope="col">Art</th>
              <th scope="col" className="num">Antal stk.</th>
              <th scope="col" className="num">Kg</th>
              <th scope="col" className="num">Gns. vægt (g)</th>
              <th scope="col">Note</th>
            </tr>
          </thead>
          <tbody>
            {state.rows.map((row) => (
              <tr key={row.id}>
                <td>{date.format(new Date(`${row.dato}T00:00:00`))}</td>
                <td>
                  {haendelseNavn[row.type] ?? row.type}
                  {row.type === 'flyt_ud' && row.modpartTank && <> til {row.modpartTank}</>}
                  {row.type === 'flyt_ind' && row.modpartTank && <> fra {row.modpartTank}</>}
                  {row.type === 'proevevejning' && row.fraAntalStk !== null && row.fraBiomasseKg !== null && (
                    <><br /><small>Dam: {number.format(row.fraBiomasseKg)} → {number.format(
                      Math.round((row.fraAntalStk * row.biomasseKg * 1000) / row.antalStk) / 1000)} kg</small></>
                  )}
                </td>
                <td>{row.fiskeart ?? '–'}</td>
                <td className="num">{maengde(row, row.fraAntalStk, row.antalStk, whole)}</td>
                <td className="num">{maengde(row, row.fraBiomasseKg, row.biomasseKg, number)}</td>
                <td className="num">{row.gnsVaegtGr === null ? '–' : number.format(row.gnsVaegtGr)}</td>
                <td className="note">{row.note ?? ''}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      <div className="actions">
        <button type="button" onClick={() => dialog.current?.close()}>Luk</button>
      </div>
    </dialog>
  )
}
