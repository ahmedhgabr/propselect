import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import type { Failure, Result } from './api.ts'
import { failureText, useAdmin } from './messages.ts'

export type Field = {
  name: string
  label: string
  type?: 'text' | 'email' | 'password' | 'number' | 'select' | 'checkbox' | 'textarea' | 'date'
  value?: string | number | boolean | null
  options?: { value: string; label: string }[]
  hint?: string
  dir?: 'ltr' | 'rtl'
  autoComplete?: string
  min?: number
  /** Offered while typing; other values are fine too. */
  suggestions?: string[]
}

export type Values = Record<string, string | number | boolean | null>

type FormProps<T> = {
  fields: Field[]
  submitLabel: string
  submit: (values: Values) => Promise<Result<T>>
  done: (data: T) => void
  onCancel?: () => void
}

export function Form<T>({ fields, submitLabel, submit, done, onCancel }: FormProps<T>) {
  const { a } = useAdmin()
  const id = useId()
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    if (busy) return
    const form = e.currentTarget
    const data = new FormData(form)
    const values: Values = {}
    for (const f of fields) {
      const raw = String(data.get(f.name) ?? '')
      values[f.name] = f.type === 'checkbox' ? raw === 'on' : f.type === 'number' ? (raw === '' ? null : Number(raw)) : raw === '' ? null : raw
    }
    setBusy(true)
    setFailure(null)
    const result = await submit(values)
    setBusy(false)
    if (result.ok) return done(result.data)
    setFailure(result)
    const first = fields.find((f) => result.errors?.[f.name])
    if (first) (form.elements.namedItem(first.name) as HTMLElement | null)?.focus()
  }

  // Problems with fields that aren't on this form still have to be shown somewhere.
  const general = failure && !fields.some((f) => failure.errors?.[f.name])
  return (
    <form className="form" onSubmit={onSubmit} noValidate>
      {fields.map((f) => {
        const code = failure?.errors?.[f.name]?.[0]
        const shared = {
          id: `${id}-${f.name}`,
          name: f.name,
          'aria-invalid': !!code,
          'aria-describedby': [f.hint && `${id}-${f.name}-hint`, code && `${id}-${f.name}-error`].filter(Boolean).join(' ') || undefined,
        }
        return (
          <div key={f.name} className={f.type === 'checkbox' ? 'field check' : 'field'}>
            <label htmlFor={shared.id}>{f.label}</label>
            {f.type === 'select' ? (
              <select {...shared} defaultValue={String(f.value ?? '')}>
                {f.options?.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
              </select>
            ) : f.type === 'textarea' ? (
              <textarea {...shared} rows={4} dir={f.dir} defaultValue={String(f.value ?? '')} />
            ) : f.type === 'checkbox' ? (
              <input {...shared} type="checkbox" defaultChecked={!!f.value} />
            ) : (
              <input {...shared} type={f.type ?? 'text'} dir={f.dir} defaultValue={String(f.value ?? '')} autoComplete={f.autoComplete ?? 'off'}
                step={f.type === 'number' ? 'any' : undefined} min={f.min} list={f.suggestions?.length ? `${shared.id}-list` : undefined} />
            )}
            {!!f.suggestions?.length && <datalist id={`${shared.id}-list`}>{f.suggestions.map((s) => <option key={s} value={s} />)}</datalist>}
            {f.hint && <span className="muted small" id={`${id}-${f.name}-hint`}>{f.hint}</span>}
            {code && <span className="error" id={`${id}-${f.name}-error`}>{a.errors[code] ?? a.errors.invalid}</span>}
          </div>
        )
      })}
      {general && <p className="error" role="alert">{failureText(failure, a)}</p>}
      <div className="form-actions">
        <button className="button" disabled={busy}>{busy ? a.saving : submitLabel}</button>
        {onCancel && <button type="button" className="button plain" onClick={onCancel}>{a.cancel}</button>}
      </div>
    </form>
  )
}

export function Dialog({ title, onClose, wide, children }: { title: string; onClose: () => void; wide?: boolean; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)
  const id = useId()
  useEffect(() => {
    const dialog = ref.current
    dialog?.showModal()
    return () => dialog?.close()
  }, [])
  return (
    <dialog ref={ref} className={wide ? 'wide' : undefined} aria-labelledby={id} onCancel={(e) => {
      if (e.target !== e.currentTarget) return // Closing a file chooser inside the dialog is not closing the dialog.
      e.preventDefault()
      onClose()
    }}>
      <h2 id={id}>{title}</h2>
      {children}
    </dialog>
  )
}
