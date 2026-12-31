import type { Result } from './api.ts'
import { Dialog, Form, type Values } from './Form.tsx'
import { useAdmin } from './messages.ts'
import type { Text } from '../api/types.ts'
import { sortZones } from '../masterplan/borders.ts'
import type { BuildingItem } from './types.ts'

type Props = { buildings: BuildingItem[]; live: boolean; zoneWord: Text | null; create: (values: Values) => Promise<Result<BuildingItem>>; done: (building: BuildingItem) => void; cancel: () => void }

/** Asks for the few details a building needs, right after its shape was marked on the drawing. */
export function NewBuilding({ buildings, live, zoneWord, create, done, cancel }: Props) {
  const { a, text } = useAdmin()
  const last = buildings[buildings.length - 1]
  return (
    <Dialog title={a.newBuilding} onClose={cancel}>
      {live && <p>{a.planNewLive}</p>}
      <Form submitLabel={a.planNewSave} submit={create} done={done} onCancel={cancel} fields={[
        { name: 'code', label: a.code, value: nextCode(buildings), dir: 'ltr', hint: last ? undefined : a.planCodeHint },
        ...(zoneWord ? [{ name: 'zone', label: text(zoneWord), value: last?.zone, suggestions: sortZones(buildings.map((b) => b.zone)), hint: a.zoneOptional }] : []),
        { name: 'lowestFloor', label: a.lowestFloor, type: 'number', value: last?.lowestFloor },
        { name: 'highestFloor', label: a.highestFloor, type: 'number', value: last?.highestFloor, hint: a.floorsHint },
        { name: 'nameEn', label: a.nameEn, dir: 'ltr' },
        { name: 'nameAr', label: a.nameAr, dir: 'rtl', hint: a.planNameHint },
      ]} />
    </Dialog>
  )
}

/** Counts on from the newest building: 91-12, then 91-13. */
function nextCode(buildings: BuildingItem[]) {
  const parts = /^(.*?)(\d+)$/.exec(buildings[buildings.length - 1]?.code ?? '')
  if (!parts) return ''
  const used = new Set(buildings.map((b) => b.code.toLowerCase()))
  for (let n = Number(parts[2]) + 1; ; n++) {
    const code = parts[1] + String(n).padStart(parts[2].length, '0')
    if (!used.has(code.toLowerCase())) return code
  }
}
