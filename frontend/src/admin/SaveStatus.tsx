import { usePlanWords } from './messages.ts'
import type { SaveState } from './useAutosave.ts'

/** One line under an editor that saves by itself. */
export function SaveStatus({ save, reload, units }: { save: { state: SaveState; problem: string; retry: () => void }; reload: () => void; units?: boolean }) {
  const a = usePlanWords(units)
  return (
    <p className={save.state === 'saved' || save.state === 'saving' ? 'muted' : 'error'} role="status">
      {save.state === 'saved' ? a.planSaved : save.state === 'saving' ? a.saving : save.state === 'conflict' ? a.planConflict : save.problem}
      {save.state === 'failed' && <> <button className="link" onClick={save.retry}>{a.retry}</button></>}
      {save.state === 'conflict' && <> <button className="link" onClick={reload}>{a.planReload}</button></>}
    </p>
  )
}
