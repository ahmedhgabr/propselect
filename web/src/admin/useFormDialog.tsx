import { useState } from 'react'
import type { Result } from './api.ts'
import { Dialog, Form, type Field, type Values } from './Form.tsx'
import { useAdmin } from './messages.ts'

export type DialogState = { title: string; text?: string; fields: Field[]; submitLabel?: string; submit: (values: Values) => Promise<Result<unknown>>; done?: (data: unknown) => void }

/** Shows one dialog at a time and reloads the page's data after each attempt that may have changed it. */
export function useFormDialog(reload: () => void) {
  const { a } = useAdmin()
  const [state, setState] = useState<DialogState | null>(null)
  const close = () => setState(null)
  const dialog = state && (
    <Dialog title={state.title} onClose={close}>
      {state.text && <p>{state.text}</p>}
      <Form
        fields={state.fields}
        submitLabel={state.submitLabel ?? a.save}
        onCancel={close}
        submit={async (values) => {
          const result = await state.submit(values)
          if (result.ok || result.code === 'changed') reload()
          return result
        }}
        done={(data) => {
          close()
          state.done?.(data)
        }}
      />
    </Dialog>
  )
  return { open: setState, dialog }
}
