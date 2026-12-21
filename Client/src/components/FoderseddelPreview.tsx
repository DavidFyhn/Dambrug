import { useState } from 'react'
import type { Fodringsark, FodringsarkDam } from '../api/fodringsark'

type Props = {
  ark: Fodringsark
  farmName: string
  onClose: () => void
  /** Heading of the toolbar; defaults to "Udskriv fodersedler". */
  titel?: string
}

/** Empty lines at the bottom of each sheet, for writing by hand. */
const EKSTRA_LINJER = 3

const en = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 1, maximumFractionDigits: 1 })
const helt = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 0 })
/** Feed: two decimals for small ponds (4,35), at least one for the rest (14,0). */
const foder = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 1, maximumFractionDigits: 2 })
/** Dead fish in kg: up to three decimals, as registered (0,213). */
const doedeKg = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 3 })
const pille = new Intl.NumberFormat('da-DK', { maximumFractionDigits: 1 })
const dato = new Intl.DateTimeFormat('da-DK', { dateStyle: 'short' })
const dagNavn = new Intl.DateTimeFormat('da-DK', { weekday: 'long' })

const tilDato = (value: string) => new Date(`${value}T00:00:00`)

/** All dates of the sheet, as yyyy-mm-dd. */
function datoer(ark: Fodringsark) {
  const start = tilDato(ark.fra)
  return Array.from({ length: ark.dage }, (_, i) => {
    const d = new Date(start)
    d.setDate(start.getDate() + i)
    return d.toLocaleDateString('sv-SE')
  })
}

/** "7,3 °C" when every pond with fish has the same temperature, otherwise the range. */
function temperatur(damme: FodringsarkDam[]) {
  const temps = [...new Set(damme.filter((d) => d.antalStk > 0 && d.tempC !== null).map((d) => d.tempC as number))]
  if (temps.length === 0) return '–'
  const min = Math.min(...temps)
  const max = Math.max(...temps)
  return min === max ? `${en.format(min)} °C` : `${en.format(min)}–${en.format(max)} °C`
}

/**
 * Print preview of the feeding sheet as "fodersedler": one A4 page per day, laid out like the
 * dambrug's own paper sheet, with empty columns for dead fish and notes.
 */
export function FoderseddelPreview({ ark, farmName, onClose, titel = 'Udskriv fodersedler' }: Props) {
  const alle = datoer(ark)
  const [valg, setValg] = useState<'alle' | string>('alle')
  const sider = valg === 'alle' ? alle : [valg]

  return (
    <div className="print-preview">
      <div className="print-toolbar no-print">
        <h2>{titel}</h2>
        <label>
          Udskriv{' '}
          <select value={valg} onChange={(e) => setValg(e.target.value)}>
            <option value="alle">Alle dage ({alle.length} {alle.length === 1 ? 'side' : 'sider'})</option>
            {alle.map((d) => (
              <option key={d} value={d}>Kun {dagNavn.format(tilDato(d))} {dato.format(tilDato(d))}</option>
            ))}
          </select>
        </label>
        <button type="button" className="primary" onClick={() => window.print()}>Udskriv</button>
        <button type="button" className="danger" onClick={onClose}>Luk</button>
        <small>Sådan ser siderne ud på papir (A4 stående). Tjek dem, før du sender dem til printeren.</small>
      </div>

      <div className="print-sider">
        {sider.map((d) => <Seddel key={d} ark={ark} dato={d} farmName={farmName} />)}
      </div>
    </div>
  )
}

/**
 * Kilo and g/stk for a pond on a day: the worked-out day if there is one; otherwise the last day that could
 * be worked out, or the pond's numbers now (e.g. fish too small for the feed). Empty ponds get nothing.
 */
function tal(dam: FodringsarkDam, dag: string) {
  if (dam.antalStk === 0) return null
  const tidligere = dam.dage.filter((d) => d.dato <= dag).at(-1)
  return tidligere
    ? { kilo: tidligere.biomasseKg, gram: tidligere.gnsVaegtGr, pille: tidligere.pilleMm }
    : { kilo: dam.biomasseKg, gram: dam.gnsVaegtGr, pille: dam.pilleMm }
}

function Seddel({ ark, dato: dag, farmName }: { ark: Fodringsark; dato: string; farmName: string }) {
  const linjer = ark.damme.map((dam) => ({
    dam,
    dag: dam.dage.find((d) => d.dato === dag) ?? null,
    tal: tal(dam, dag),
    doede: ark.doede.find((d) => d.damId === dam.damId && d.dato === dag) ?? null,
  }))
  const foderIalt = linjer.reduce((sum, l) => sum + (l.dag?.foderKg ?? 0), 0)
  const doedeStkIalt = linjer.reduce((sum, l) => sum + (l.doede?.antalStk ?? 0), 0)
  const doedeKgIalt = linjer.reduce((sum, l) => sum + (l.doede?.biomasseKg ?? 0), 0)
  // With several feedings a day the sheet also shows each feeding's share of the day's feed.
  const gange = ark.fodringerPrDag
  const delt = gange > 1
  const kolonner = delt ? 11 : 10

  return (
    <article className="print-side" aria-label={`Foderseddel ${dato.format(tilDato(dag))}`}>
      <header className="seddel-hoved">
        <h3>Foderseddel</h3>
        <span>Dato: <strong>{dato.format(tilDato(dag))}</strong> ({dagNavn.format(tilDato(dag))})</span>
        <span>Temperatur: <strong>{temperatur(ark.damme)}</strong></span>
        {delt && <span>Fodres: <strong>{gange} gange</strong></span>}
        <span className="seddel-farm">{farmName}</span>
      </header>

      <table className="seddel">
        <thead>
          <tr>
            <th scope="col">Dam</th>
            <th scope="col" className="num">Kilo</th>
            <th scope="col" className="num">G/stk</th>
            <th scope="col" className="num">Antal</th>
            <th scope="col">Fodertype</th>
            <th scope="col" className="num">Pille str.</th>
            <th scope="col" className="num">Foder kg</th>
            {delt && <th scope="col" className="num">Pr. fodring</th>}
            <th scope="col" className="skriv">Døde kg</th>
            <th scope="col" className="skriv">Døde stk</th>
            <th scope="col" className="note-felt">Note</th>
          </tr>
        </thead>
        <tbody>
          {linjer.map(({ dam, dag: d, tal: t, doede }) => (
            <tr key={dam.damId}>
              <th scope="row">{dam.tank ?? `#${dam.damId}`}</th>
              <td className="num">{t ? en.format(t.kilo) : ''}</td>
              <td className="num">{t && t.gram !== null ? en.format(t.gram) : ''}</td>
              <td className="num">{dam.antalStk > 0 ? helt.format(dam.antalStk) : ''}</td>
              <td>{dam.antalStk > 0 ? dam.fodertype ?? '' : ''}</td>
              <td className="num">{t && t.pille !== null ? `${pille.format(t.pille)} mm` : ''}</td>
              <td className="num"><strong>{d ? foder.format(d.foderKg) : ''}</strong></td>
              {delt && <td className="num">{d ? foder.format(d.foderKg / gange) : ''}</td>}
              <td className="skriv num">{doede ? doedeKg.format(doede.biomasseKg) : ''}</td>
              <td className="skriv num">{doede ? helt.format(doede.antalStk) : ''}</td>
              <td className="note-felt">
                {dam.antalStk > 0 && !d && dam.besked ? <small>{dam.besked}</small> : ''}
                {d?.fodretKg !== undefined ? <small>Fodret: {foder.format(d.fodretKg)} kg{d.note ? '. ' : ''}</small> : ''}
                {d?.note ? <small>{d.note}</small> : ''}
              </td>
            </tr>
          ))}
          {Array.from({ length: EKSTRA_LINJER }, (_, i) => (
            <tr key={`tom-${i}`} aria-hidden="true">
              {Array.from({ length: kolonner }, (_, j) => <td key={j} />)}
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <th scope="row" colSpan={6}>Foder i alt</th>
            <td className="num"><strong>{foder.format(foderIalt)}</strong></td>
            {delt && <td className="num">{foder.format(foderIalt / gange)}</td>}
            <td className="skriv num">{doedeStkIalt > 0 ? doedeKg.format(doedeKgIalt) : ''}</td>
            <td className="skriv num">{doedeStkIalt > 0 ? helt.format(doedeStkIalt) : ''}</td>
            <td className="note-felt" />
          </tr>
        </tfoot>
      </table>
    </article>
  )
}
