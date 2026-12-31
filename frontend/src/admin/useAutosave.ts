import { useEffect, useRef, useState } from 'react'
import type { Point } from '../masterplan/outline.ts'
import { send } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import type { PlanDetails } from './types.ts'

export type Shapes = Record<string, Point[]>
/** Everything a draft holds besides its drawing. Borders are stored by zone, and only those that someone adjusted. */
export type Marks = { shapes: Shapes; borders: Shapes }
export type SaveState = 'saved' | 'saving' | 'failed' | 'conflict'

export const round = (n: number) => Math.min(1, Math.max(0, Math.round(n * 1e5) / 1e5))
export const toMarks = (plan: PlanDetails): Marks => ({
  shapes: Object.fromEntries(plan.shapes.map((s) => [s.buildingId, s.points])),
  borders: Object.fromEntries(plan.borders.map((b) => [b.zone, b.points])),
})

/** Saves after every change, one request at a time, always sending the newest state. */
export function useAutosave(url: string, plan: PlanDetails) {
  const { a } = useAdmin()
  const [marks, setMarks] = useState<Marks>(() => toMarks(plan))
  const [state, setState] = useState<SaveState>('saved')
  const [problem, setProblem] = useState('')
  const [rowVersion, setRowVersion] = useState(plan.rowVersion)
  const work = useRef({ marks, rowVersion: plan.rowVersion, dirty: false, busy: false })

  async function flush() {
    const w = work.current
    if (w.busy) return
    w.busy = true
    setState('saving')
    while (w.dirty) {
      w.dirty = false
      const body = { rowVersion: w.rowVersion, shapes: Object.entries(w.marks.shapes).map(([buildingId, points]) => ({ buildingId, points })), borders: Object.entries(w.marks.borders).map(([zone, points]) => ({ zone, points })) }
      const r = await send<{ rowVersion: string }>('PUT', `${url}/draft`, body)
      if (!r.ok) {
        w.dirty = true
        w.busy = false
        setProblem(failureText(r, a))
        return setState(r.status === 409 || r.status === 404 ? 'conflict' : 'failed')
      }
      w.rowVersion = r.data.rowVersion
      setRowVersion(w.rowVersion)
    }
    w.busy = false
    setState('saved')
  }
  const change = (next: Marks) => {
    work.current.marks = next
    work.current.dirty = true
    setMarks(next)
    void flush()
  }

  useEffect(() => {
    if (state === 'saved') return
    const warn = (e: BeforeUnloadEvent) => e.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [state])
  return { marks, change, state, problem, rowVersion, retry: () => void flush() }
}
