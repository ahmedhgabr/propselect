import { useState } from 'react'
import { send } from './api.ts'
import { fileProblem, useAdmin } from './messages.ts'
import type { ProjectDetails } from './types.ts'
import type { useFormDialog } from './useFormDialog.tsx'

const maxBytes = 20_000_000
const maxPhotos = 12

type Props = { project: ProjectDetails; url: string; manage: boolean; reload: () => void; form: ReturnType<typeof useFormDialog> }

export function PhotosAdmin({ project, url, manage, reload, form }: Props) {
  const { a, number } = useAdmin()
  const [busy, setBusy] = useState('')
  const [problems, setProblems] = useState<string[]>([])
  const photos = project.photos
  const full = photos.length >= maxPhotos

  async function upload(input: HTMLInputElement) {
    const files = [...(input.files ?? [])]
    input.value = ''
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
      const r = await send('POST', `${url}/photos`, data)
      if (r.ok) continue
      failed.push(r.code === 'tooManyPhotos' ? a.errors.tooManyPhotos : `${file.name}: ${r.errors?.file?.[0] === 'notImage' || r.errors?.file?.[0] === 'pdf' ? a.photoNotImage : fileProblem(r, a)}`)
      if (r.code === 'tooManyPhotos') break
    }
    setBusy('')
    setProblems(failed)
    reload()
  }
  async function move(from: number, to: number) {
    const ids = photos.map((p) => p.id)
    ids.splice(to, 0, ...ids.splice(from, 1))
    setBusy(a.saving)
    const r = await send('PUT', `${url}/photos/order`, { ids })
    setBusy('')
    setProblems(r.ok ? [] : [r.code === 'changed' ? a.photosChanged : fileProblem(r, a)])
    reload()
  }
  return (
    <section>
      <div className="section-head">
        <div><h2>{a.photos}</h2><p className="muted">{a.photosAbout}</p></div>
        {manage && !full && (
          <label className={`button plain file${busy ? ' busy' : ''}`}>
            {busy || a.photosAdd}
            <input type="file" multiple accept=".jpg,.jpeg,.png,.webp" disabled={!!busy} onChange={(e) => void upload(e.currentTarget)} />
          </label>
        )}
      </div>
      {problems.map((p) => <p className="error" role="alert" key={p}>{p}</p>)}
      {photos.length === 0 ? <p>{a.noPhotos}</p> : (
        <ol className="photo-grid">
          {photos.map((p, i) => (
            <li key={p.id}>
              <img src={`${url}/photos/${p.smallFileId}`} alt={a.photoNumber(number(i + 1))} loading="lazy" />
              {i === 0 && <span className="cover">{a.photoCover}</span>}
              {manage && (
                <div className="photo-actions">
                  <button className="link" disabled={!!busy || i === 0} onClick={() => void move(i, i - 1)}>{a.photoEarlier}<span className="hidden"> {number(i + 1)}</span></button>
                  <button className="link" disabled={!!busy || i === photos.length - 1} onClick={() => void move(i, i + 1)}>{a.photoLater}<span className="hidden"> {number(i + 1)}</span></button>
                  <button className="link danger" disabled={!!busy} onClick={() => form.open({ title: a.photoDelete(number(i + 1)), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${url}/photos/${p.id}`) })}>{a.delete}<span className="hidden"> {number(i + 1)}</span></button>
                </div>
              )}
            </li>
          ))}
        </ol>
      )}
    </section>
  )
}
