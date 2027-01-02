import { dayFromNow } from '../day.ts'
import { send, useLoad } from './api.ts'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import type { Person, Reservation } from './types.ts'
import type { DialogState } from './useFormDialog.tsx'

/** The form that says who holds a unit and until when, for a new reservation or a current one. */
export function useReservation(): (unit: { unitId: string; number: string; version: string; reservation: Reservation | null }, askId?: string) => DialogState {
  const { a } = useAdmin()
  const w = useWorkspace()
  const people = useLoad<Person[]>(`${w.api}/reservations/people`).data ?? []
  return ({ unitId, number, version, reservation: r }, askId) => ({
    title: r ? a.reservationOf(number) : a.reserveUnit(number),
    submitLabel: r ? undefined : a.reserve,
    fields: [
      { name: 'holderId', label: a.holder, type: 'select', value: r && !r.hasLeft ? r.holderId : r ? '' : people.find((p) => p.isYou)?.id,
        options: [...(r?.hasLeft ? [{ value: '', label: a.choose }] : []), ...people.map((p) => ({ value: p.id, label: p.isYou ? a.holderMe(p.name) : p.name }))] },
      { name: 'endsOn', label: a.endsOn, type: 'date', value: r?.endsOn ?? dayFromNow(7), hint: a.endsOnHint },
      { name: 'note', label: a.reservationNote, type: 'textarea', value: r?.note, hint: a.reservationNoteHint },
    ],
    submit: (v) => send('PUT', `${w.api}/units/${unitId}/reservation`, { ...v, version, askId }),
  })
}
