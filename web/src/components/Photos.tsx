import { useEffect, useRef, useState } from 'react'
import type { Photo } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'

/** A row of photos to swipe through. Pressing one shows it large. */
export function Photos({ photos, name }: { photos: Photo[]; name: string }) {
  const { t } = useLanguage()
  const [open, setOpen] = useState<number | null>(null)
  const alt = (i: number) => t.photoOf(name, i + 1, photos.length)
  return (
    <section className="photos" aria-labelledby="photos">
      <h2 id="photos">{t.photos}</h2>
      <ul>
        {photos.map((p, i) => (
          <li key={p.smallUrl}>
            <button onClick={() => setOpen(i)}><img src={p.smallUrl} alt={alt(i)} width={p.width} height={p.height} loading="lazy" /></button>
          </li>
        ))}
      </ul>
      {open !== null && <Viewer photo={photos[open]} alt={alt(open)} last={photos.length - 1} index={open} show={setOpen} />}
    </section>
  )
}

function Viewer({ photo, alt, index, last, show }: { photo: Photo; alt: string; index: number; last: number; show: (index: number | null) => void }) {
  const { t, lang } = useLanguage()
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const dialog = ref.current
    dialog?.showModal()
    return () => dialog?.close()
  }, [])
  const go = (to: number) => to >= 0 && to <= last && show(to)
  const forward = lang === 'ar' ? 'ArrowLeft' : 'ArrowRight'
  return (
    <dialog ref={ref} className="viewer" aria-label={alt}
      onKeyDown={(e) => (e.key === 'ArrowLeft' || e.key === 'ArrowRight') && go(index + (e.key === forward ? 1 : -1))}
      onCancel={(e) => {
        e.preventDefault()
        show(null)
      }}>
      {/* The small version is already here, so it fills in until the large one arrives. */}
      <img key={photo.largeUrl} src={photo.largeUrl} alt={alt} style={{ backgroundImage: `url("${photo.smallUrl}")`, aspectRatio: `${photo.width} / ${photo.height}` }} />
      <div className="viewer-bar">
        <button disabled={index === 0} onClick={() => go(index - 1)}>{t.previous}</button>
        <span>{index + 1} / {last + 1}</span>
        <button disabled={index === last} onClick={() => go(index + 1)}>{t.next}</button>
        <button onClick={() => show(null)}>{t.close}</button>
      </div>
    </dialog>
  )
}
