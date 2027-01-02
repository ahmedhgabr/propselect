import { useEffect, useRef, useState, type ReactNode } from 'react'
import type { Photo } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'

/** Says whether a picture is real, and from when, or a render. */
export function PhotoLabel({ photo }: { photo: Pick<Photo, 'kind' | 'takenOn'> }) {
  const { t, date } = useLanguage()
  if (!photo.kind) return null
  return <span className={`photo-label ${photo.kind}`}>{photo.kind === 'render' ? t.render : <>{t.realPhoto} · <time dateTime={photo.takenOn!}>{date(photo.takenOn!)}</time></>}</span>
}

type Props = { photos: Photo[]; name: string; title: string; about?: ReactNode; nameOf?: (code: string) => string }

/** A row of photos to swipe through. Pressing one shows it large. */
export function Photos({ photos, name, title, about, nameOf }: Props) {
  const { t, text } = useLanguage()
  const [open, setOpen] = useState<number | null>(null)
  const alt = (i: number) => (photos[i].note ? text(photos[i].note!) : t.photoOf(name, i + 1, photos.length))
  const caption = (p: Photo) => [p.buildingCode && nameOf?.(p.buildingCode), p.note && text(p.note)].filter(Boolean).join(' · ')
  return (
    <section className="photos">
      <h2>{title}</h2>
      {about}
      <ul>
        {photos.map((p, i) => (
          <li key={p.smallUrl}>
            <button onClick={() => setOpen(i)}><img src={p.smallUrl} alt={alt(i)} width={p.width} height={p.height} loading="lazy" /></button>
            <PhotoLabel photo={p} />
            {caption(p) && <p className="small">{caption(p)}</p>}
          </li>
        ))}
      </ul>
      {open !== null && <Viewer photo={photos[open]} alt={alt(open)} caption={caption(photos[open])} last={photos.length - 1} index={open} show={setOpen} />}
    </section>
  )
}

/** Fills the window with something dark to look at pictures on. */
export function PictureDialog({ label, close, onKey, children }: { label: string; close: () => void; onKey?: (step: 1 | -1) => void; children: ReactNode }) {
  const { lang } = useLanguage()
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const dialog = ref.current
    dialog?.showModal()
    return () => dialog?.close()
  }, [])
  const forward = lang === 'ar' ? 'ArrowLeft' : 'ArrowRight'
  return (
    <dialog ref={ref} className="viewer" aria-label={label}
      onKeyDown={(e) => (e.key === 'ArrowLeft' || e.key === 'ArrowRight') && !(e.target instanceof HTMLInputElement) && onKey?.(e.key === forward ? 1 : -1)}
      onCancel={(e) => {
        e.preventDefault()
        close()
      }}>
      {children}
    </dialog>
  )
}

/** The small version is already here, so it fills in until the large one arrives. */
export const LargePicture = ({ photo, alt }: { photo: Photo; alt: string }) =>
  <img key={photo.largeUrl} src={photo.largeUrl} alt={alt} style={{ backgroundImage: `url("${photo.smallUrl}")`, aspectRatio: `${photo.width} / ${photo.height}` }} />

function Viewer({ photo, alt, caption, index, last, show }: { photo: Photo; alt: string; caption: string; index: number; last: number; show: (index: number | null) => void }) {
  const { t } = useLanguage()
  const go = (to: number) => to >= 0 && to <= last && show(to)
  return (
    <PictureDialog label={alt} close={() => show(null)} onKey={(step) => go(index + step)}>
      <LargePicture photo={photo} alt={alt} />
      <div className="viewer-bar">
        {(photo.kind || caption) && <p><PhotoLabel photo={photo} /> {caption}</p>}
        <button disabled={index === 0} onClick={() => go(index - 1)}>{t.previous}</button>
        <span>{index + 1} / {last + 1}</span>
        <button disabled={index === last} onClick={() => go(index + 1)}>{t.next}</button>
        <button onClick={() => show(null)}>{t.close}</button>
      </div>
    </PictureDialog>
  )
}
