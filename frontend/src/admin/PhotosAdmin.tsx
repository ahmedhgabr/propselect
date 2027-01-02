import { useState } from 'react'
import { PhotoLabel } from '../components/Photos.tsx'
import { send, type Result } from './api.ts'
import type { Field, Values } from './Form.tsx'
import { fileProblem, useAdmin } from './messages.ts'
import type { PhotoItem, ProjectDetails, UnitType } from './types.ts'
import type { useFormDialog } from './useFormDialog.tsx'

const maxBytes = 20_000_000

type Props = { project: ProjectDetails; types: UnitType[]; url: string; manage: boolean; reload: () => void; form: ReturnType<typeof useFormDialog> }

// Where a picture is shown, as one choice: "", "progress", "progress:<building>", "building:<id>" or "type:<id>".
const placeOf = (p: PhotoItem) => (p.isProgress ? (p.buildingId ? `progress:${p.buildingId}` : 'progress') : p.buildingId ? `building:${p.buildingId}` : p.unitTypeId ? `type:${p.unitTypeId}` : 'project')

export function PhotosAdmin({ project, types, url, manage, reload, form }: Props) {
  const { a, text, number, date } = useAdmin()
  const [busy, setBusy] = useState('')
  const [problems, setProblems] = useState<string[]>([])

  const fields = (p?: PhotoItem): Field[] => [
    {
      name: 'place', label: a.photoPlace, type: 'select', value: p ? placeOf(p) : 'project', options: [
        { value: 'project', label: a.photoPlaces.project },
        { value: 'progress', label: a.photoPlaces.progress },
        ...project.buildings.map((b) => ({ value: `progress:${b.id}`, label: a.photoPlaces.progressOf(text(b.name)) })),
        ...project.buildings.map((b) => ({ value: `building:${b.id}`, label: a.photoPlaces.building(text(b.name)) })),
        ...types.map((x) => ({ value: `type:${x.id}`, label: a.photoPlaces.type(text(x.name)) })),
      ],
    },
    { name: 'kind', label: a.photoKind, type: 'select', value: p?.kind, options: [{ value: '', label: a.choose }, { value: 'real', label: a.photoReal }, { value: 'render', label: a.photoRender }] },
    { name: 'takenOn', label: a.photoTaken, type: 'date', value: p?.takenOn, hint: a.photoTakenHint },
    ...(project.spots.length > 0 ? [{ name: 'spotId', label: a.photoSpot, type: 'select' as const, value: p?.spotId, options: [{ value: '', label: a.photoNoSpot }, ...project.spots.map((s) => ({ value: s.id, label: text(s.name) }))] }] : []),
    { name: 'noteEn', label: a.photoNoteEn, value: p?.noteEn, dir: 'ltr' },
    { name: 'noteAr', label: a.photoNoteAr, value: p?.noteAr, dir: 'rtl', hint: a.photoNoteHint },
  ]
  const details = ({ place, ...v }: Values) => {
    const [where, id = null] = String(place).split(':')
    return { ...v, isProgress: where === 'progress', buildingId: where === 'type' ? null : id, unitTypeId: where === 'type' ? id : null }
  }

  async function upload(files: File[], values: Values): Promise<Result<unknown>> {
    const failed: string[] = []
    setProblems([])
    // One at a time, so the photos keep the order in which they were chosen.
    for (const [i, file] of files.entries()) {
      setBusy(a.photoUploading(number(i + 1), number(files.length)))
      if (file.size > maxBytes) {
        failed.push(`${file.name}: ${a.planErrors.tooLarge}`)
        continue
      }
      const data = new FormData()
      data.set('file', file)
      data.set('details', JSON.stringify(details(values)))
      const r = await send('POST', `${url}/photos`, data)
      if (r.ok) continue
      if (r.errors && !r.errors.file) {
        setBusy('')
        return r // Something in the form, which is still open.
      }
      failed.push(r.code === 'tooManyPhotos' ? a.errors.tooManyPhotos : `${file.name}: ${r.errors?.file?.[0] === 'notImage' || r.errors?.file?.[0] === 'pdf' ? a.photoNotImage : fileProblem(r, a)}`)
      if (r.code === 'tooManyPhotos') break
    }
    setBusy('')
    setProblems(failed)
    return { ok: true, data: null }
  }
  function choose(input: HTMLInputElement) {
    const files = [...(input.files ?? [])]
    input.value = ''
    if (files.length > 0) form.open({ title: a.photosChosen(number(files.length)), fields: fields(), submitLabel: a.photosAdd, submit: (v) => upload(files, v) })
  }
  async function move(photos: PhotoItem[], from: number, to: number) {
    const ids = photos.map((p) => p.id)
    ids.splice(to, 0, ...ids.splice(from, 1))
    setBusy(a.saving)
    const r = await send('PUT', `${url}/photos/order`, { ids })
    setBusy('')
    setProblems(r.ok ? [] : [r.code === 'changed' ? a.photosChanged : fileProblem(r, a)])
    reload()
  }

  const grid = (photos: PhotoItem[], ordered: boolean, cover = false) => (
    <ol className="photo-grid">
      {photos.map((p, i) => {
        const building = p.isProgress && project.buildings.find((b) => b.id === p.buildingId)
        const spot = project.spots.find((s) => s.id === p.spotId)
        const about = [building && text(building.name), spot && text(spot.name), p.noteEn && text({ en: p.noteEn, ar: p.noteAr! })].filter(Boolean).join(' · ')
        return (
          <li key={p.id}>
            <img src={`${url}/photos/${p.smallFileId}`} alt={a.photoNumber(number(i + 1))} loading="lazy" />
            {cover && i === 0 && <span className="cover">{a.photoCover}</span>}
            {p.kind ? <PhotoLabel photo={p} /> : <span className="photo-label error">{a.photoUnlabelled}</span>}
            {about && <p className="small">{about}</p>}
            {manage && (
              <div className="photo-actions">
                <button className="link" disabled={!!busy} onClick={() => form.open({ title: a.photoEdit, fields: fields(p), submit: (v) => send('PUT', `${url}/photos/${p.id}`, details(v)) })}>{a.edit}<span className="hidden"> {number(i + 1)}</span></button>
                {ordered && photos.length > 1 && <>
                  <button className="link" disabled={!!busy || i === 0} onClick={() => void move(photos, i, i - 1)}>{a.photoEarlier}<span className="hidden"> {number(i + 1)}</span></button>
                  <button className="link" disabled={!!busy || i === photos.length - 1} onClick={() => void move(photos, i, i + 1)}>{a.photoLater}<span className="hidden"> {number(i + 1)}</span></button>
                </>}
                <button className="link danger" disabled={!!busy} onClick={() => form.open({ title: a.photoDelete(number(i + 1)), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${url}/photos/${p.id}`) })}>{a.delete}<span className="hidden"> {number(i + 1)}</span></button>
              </div>
            )}
          </li>
        )
      })}
    </ol>
  )
  const own = (place: string) => project.photos.filter((p) => placeOf(p) === place)
  const progress = project.photos.filter((p) => p.isProgress).sort((x, y) => y.takenOn!.localeCompare(x.takenOn!))
  const groups = [...project.buildings.map((b) => ({ id: b.id, title: text(b.name), photos: own(`building:${b.id}`) })), ...types.map((x) => ({ id: x.id, title: text(x.name), photos: own(`type:${x.id}`) }))].filter((g) => g.photos.length > 0)
  return (
    <section>
      <div className="section-head">
        <div><h2>{a.photos}</h2><p className="muted">{a.photosAbout}</p></div>
        {manage && (
          <label className={`button plain file${busy ? ' busy' : ''}`}>
            {busy || a.photosAdd}
            <input type="file" multiple accept=".jpg,.jpeg,.png,.webp" disabled={!!busy} onChange={(e) => choose(e.currentTarget)} />
          </label>
        )}
      </div>
      {problems.map((p) => <p className="error" role="alert" key={p}>{p}</p>)}
      {project.photos.length === 0 ? <p>{a.noPhotos}</p> : grid(own('project'), true, true)}
      {progress.length > 0 && <><h3>{a.photoPlaces.progress}</h3><p className="muted">{a.progressLast(date(progress[0].takenOn!))}</p>{grid(progress, false)}</>}
      {groups.map((g) => <div key={g.id}><h3>{g.title}</h3>{grid(g.photos, true)}</div>)}
    </section>
  )
}
