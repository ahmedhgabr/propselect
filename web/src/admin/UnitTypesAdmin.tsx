import { send, useLoad } from './api.ts'
import type { Field } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

export function UnitTypesAdmin() {
  const { a, text } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/unit-types`
  const load = useLoad<UnitType[]>(url)
  const form = useFormDialog(load.reload)
  const manage = w.can('manageProjects')
  const fields = (x?: UnitType): Field[] => [
    { name: 'nameEn', label: a.nameEn, value: x?.name.en, dir: 'ltr' },
    { name: 'nameAr', label: a.nameAr, value: x?.name.ar, dir: 'rtl' },
  ]
  return (
    <>
      <PageHead title={a.unitTypes}>
        {manage && <button className="button" onClick={() => form.open({ title: a.newType, fields: fields(), submit: (v) => send('POST', url, v) })}>{a.newType}</button>}
      </PageHead>
      {!load.data ? <Pending load={load} /> : load.data.length === 0 ? <p>{a.noTypes}</p> : (
        <ul className="rows">
          {load.data.map((x) => (
            <li key={x.id}>
              <span>{text(x.name)}</span>
              {manage && <span className="row-actions">
                <button className="link" onClick={() => form.open({ title: a.editType, fields: fields(x), submit: (v) => send('PUT', `${url}/${x.id}`, v) })}>{a.edit}<span className="hidden"> {text(x.name)}</span></button>
                <button className="link danger" onClick={() => form.open({ title: a.deleteType(text(x.name)), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${url}/${x.id}`) })}>{a.delete}<span className="hidden"> {text(x.name)}</span></button>
              </span>}
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
    </>
  )
}
