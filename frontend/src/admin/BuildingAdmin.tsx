import { Link, useParams } from 'react-router-dom'
import { send, useLoad } from './api.ts'
import type { Field } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { statuses, type BuildingInventory, type UnitItem, type UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

export function BuildingAdmin() {
  const { id } = useParams()
  const { a, text, money, number, floorName } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<BuildingInventory>(`${w.api}/buildings/${id}`)
  const types = useLoad<UnitType[]>(`${w.api}/unit-types`)
  const form = useFormDialog(load.reload)
  const b = load.data
  if (!b) return <Pending load={load} />
  if (!types.data) return <Pending load={types} />
  const manage = w.can('manageProjects')
  const offer = w.can('changeOffers')
  const typeName = (typeId: string) => {
    const type = types.data!.find((x) => x.id === typeId)
    return type ? text(type.name) : ''
  }

  const offerFields = (u?: UnitItem): Field[] => [
    { name: 'price', label: `${a.price} (${b.currency})`, type: 'number', value: u?.price, min: 0, hint: a.priceHint },
    { name: 'status', label: a.status, type: 'select', value: u?.status ?? 'available', options: statuses.map((s) => ({ value: s, label: a.unitStatus[s] })) },
  ]
  const unitFields = (u?: UnitItem): Field[] => [
    { name: 'number', label: a.number, value: u?.number, dir: 'ltr' },
    ...(b.floors.length > 0 ? [{
      name: 'floor', label: a.floor, type: 'select' as const, value: u?.floor ?? b.floors[0], options: b.floors.map((f) => ({ value: String(f), label: floorName(f) })),
    }] : []),
    { name: 'unitTypeId', label: a.type, type: 'select', value: u?.unitTypeId, options: [...(u ? [] : [{ value: '', label: a.choose }]), ...types.data!.map((x) => ({ value: x.id, label: text(x.name) }))] },
    { name: 'area', label: a.area, type: 'number', value: u?.area, min: 0 },
    { name: 'bedrooms', label: a.bedrooms, type: 'number', value: u?.bedrooms, min: 0 },
    { name: 'bathrooms', label: a.bathrooms, type: 'number', value: u?.bathrooms, min: 0 },
    ...offerFields(u),
  ]
  // A select gives text, while the server expects the floor as a number.
  const withFloor = (v: Record<string, unknown>) => ({ ...v, floor: v.floor == null ? null : Number(v.floor) })

  const edit = (u: UnitItem) =>
    form.open(manage
      ? { title: a.editUnit(u.number), fields: unitFields(u), submit: (v) => send('PUT', `${w.api}/units/${u.id}`, { ...withFloor(v), version: u.version }) }
      : { title: a.editUnit(u.number), fields: offerFields(u), submit: (v) => send('PUT', `${w.api}/units/${u.id}/offer`, { ...v, version: u.version }) })

  return (
    <>
      <PageHead title={text(b.name)} back={{ to: `${w.home}/projects/${b.projectId}`, label: text(b.projectName) }}>
        {manage && types.data.length > 0 && <button className="button" onClick={() => form.open({ title: a.newUnit, fields: unitFields(), submit: (v) => send('POST', `${w.api}/buildings/${b.id}/units`, withFloor(v)) })}>{a.newUnit}</button>}
      </PageHead>
      {manage && types.data.length === 0 && <p className="note">{a.needType} <Link to={`${w.home}/unit-types`}>{a.goTypes}</Link></p>}
      {b.units.length === 0 ? <p>{a.noUnits}</p> : (
        <div className="table">
          <table>
            <thead>
              <tr><th>{a.number}</th>{b.floors.length > 0 && <th>{a.floor}</th>}<th>{a.type}</th><th>{a.area}</th><th>{a.bedrooms}</th><th>{a.price}</th><th>{a.status}</th>{offer && <th><span className="hidden">{a.actions}</span></th>}</tr>
            </thead>
            <tbody>
              {b.units.map((u) => (
                <tr key={u.id}>
                  <td><strong>{u.number}</strong></td>
                  {b.floors.length > 0 && <td>{u.floor !== null && floorName(u.floor)}</td>}
                  <td>{typeName(u.unitTypeId)}</td>
                  <td>{number(u.area)}</td>
                  <td>{number(u.bedrooms)}</td>
                  <td>{u.price === null ? <span className="muted">{a.onRequest}</span> : money(u.price, b.currency)}</td>
                  <td><span className={`tag ${u.status}`}>{a.unitStatus[u.status]}</span></td>
                  {offer && <td className="row-actions">
                    <button className="link" onClick={() => edit(u)}>{a.edit}<span className="hidden"> {u.number}</span></button>
                    {manage && <button className="link danger" onClick={() => form.open({ title: a.deleteUnit(u.number), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/units/${u.id}`) })}>{a.delete}<span className="hidden"> {u.number}</span></button>}
                  </td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {form.dialog}
    </>
  )
}
