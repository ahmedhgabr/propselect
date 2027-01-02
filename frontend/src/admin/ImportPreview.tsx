import { useState } from 'react'
import type { Finishing } from '../api/types.ts'
import { usePlanName } from './importFields.ts'
import { useAdmin } from './messages.ts'
import type { ImportField, ImportPreview, ImportRow, ProjectDetails, SourceKind, Status, UnitType } from './types.ts'

type Kind = ImportRow['kind']
const shownRows = 200

/** What a list of units would change, wherever the list comes from. */
export function PreviewRows({ preview, project: p, types, source }: { preview: ImportPreview; project: ProjectDetails; types: UnitType[]; source?: { kind: SourceKind; name: string } }) {
  const { a, t, lang, text, number, money, floorName } = useAdmin()
  const planName = usePlanName(p)
  const [kind, setKind] = useState<Kind>(preview.problems > 0 && !source ? 'problem' : preview.changed > 0 ? 'changed' : preview.added > 0 || preview.problems === 0 ? 'added' : 'problem')
  const list = (fields: ImportField[]) => fields.map((f) => name(f)).join(lang === 'ar' ? '، ' : ', ')
  const name = (field: ImportField, planId?: string) => (field === 'planPrice' ? planName(planId) : field === 'zone' && p.zoneWord ? text(p.zoneWord) : a.importFields[field])
  const show = (field: ImportField, value: string | null) => {
    if (value === null) return field === 'price' ? a.onRequest : field === 'planPrice' ? a.notOnPlan : a.emptyValue
    if (field === 'price' || field === 'planPrice') return money(Number(value), p.currency)
    if (field === 'finishing') return t.finishes[value as Finishing]
    if (field === 'status') return a.unitStatus[value as Status]
    if (field === 'floor') return floorName(Number(value))
    if (field === 'type') {
      const type = types.find((x) => x.id === value)
      return type ? text(type.name) : value
    }
    if (field === 'zone') return value
    return number(Number(value))
  }
  const tabs: [Kind, number][] = [['problem', preview.problems], ['changed', preview.changed], ['added', preview.added]]
  const rowsCount = !source || source.kind === 'sheet' // Only there can people look up a row.
  const rows = preview.rows.filter((r) => r.kind === kind)
  return (
    <>
      <p>{a.unchangedText(number(preview.unchanged))}{preview.notInFile > 0 && ` ${source ? a.notInSourceText(number(preview.notInFile), source.name) : a.notInFileText(number(preview.notInFile))}`}</p>
      {source && preview.notListed.length > 0 && <NotListed units={preview.notListed} count={preview.notInFile} source={source.name} />}
      {preview.released > 0 && <p className="warn"><strong>{a.releasedText(number(preview.released))}</strong></p>}
      {preview.managedColumns.length > 0 && <p className="note">{a.managedColumns(list(preview.managedColumns))}</p>}
      {preview.ignoredColumns.length > 0 && <p className="muted">{a.ignoredColumns} <bdi>{preview.ignoredColumns.join(lang === 'ar' ? '، ' : ', ')}</bdi></p>}
      {preview.restrictedColumns.length > 0 && <p className="muted">{a.restrictedColumns} {list(preview.restrictedColumns)}</p>}
      <div className="segments" role="group" aria-label={a.previewTitle}>
        {tabs.map(([k, n]) => <button key={k} aria-pressed={k === kind} onClick={() => setKind(k)}>{a.rowKinds[k]} ({number(n)})</button>)}
      </div>
      {rows.length > 0 && (
        <div className="table">
          <table>
            <thead><tr><th>{a.unit}</th>{rowsCount && <th>{a.excelRow}</th>}<th>{kind === 'problem' ? a.whatToFix : a.details}</th></tr></thead>
            <tbody>
              {rows.slice(0, shownRows).map((r) => (
                <tr key={r.row}>
                  <td><bdi><strong>{[r.building, r.number].filter(Boolean).join(' / ') || '–'}</strong></bdi></td>
                  {rowsCount && <td>{number(r.row)}</td>}
                  <td className="wrap">
                    {r.errors.map((e) => (
                      <div key={e.field + e.planId + e.code}><strong>{name(e.field, e.planId)}:</strong> {(source?.kind === 'odoo' && a.odooRowErrors[e.code]) || (a.rowErrors[e.code] ?? a.errors.invalid)}{e.value && <> (<bdi>{e.value}</bdi>)</>}</div>
                    ))}
                    {r.kind === 'changed' && r.changes.map((c) => (
                      <div key={c.field + c.planId}>{name(c.field, c.planId)}: <bdi>{show(c.field, c.from)}</bdi> <span className="arrow" aria-hidden="true">{'→'}</span> <strong><bdi>{show(c.field, c.to)}</bdi></strong></div>
                    ))}
                    {r.kind === 'added' && r.changes.map((c) => <span className="fact" key={c.field + c.planId}><span className="muted">{name(c.field, c.planId)}</span> <bdi>{show(c.field, c.to)}</bdi></span>)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {rows.length > shownRows && <p className="muted">{a.showingRows(number(shownRows), number(rows.length))}</p>}
    </>
  )
}

export function NotListed({ units, count, source }: { units: string[]; count: number; source: string }) {
  const { a, lang, number } = useAdmin()
  return (
    <details>
      <summary>{a.notInSource(number(count), source)}</summary>
      <p><bdi>{units.join(lang === 'ar' ? '، ' : ', ')}</bdi>{count > units.length && ` ${a.andMore(number(count - units.length))}`}</p>
    </details>
  )
}
