import { useState, type CSSProperties } from 'react'
import type { Spot } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { LargePicture, PhotoLabel, PictureDialog } from './Photos.tsx'

/** One place seen on different days, beside the way it is planned to look. */
export function SpotViewer({ spot, close }: { spot: Spot; close: () => void }) {
  const { t, text, date } = useLanguage()
  const [index, setIndex] = useState(spot.photos.length - 1)
  const [share, setShare] = useState(50)
  const name = text(spot.name)
  const real = spot.photos[index]
  const render = spot.renders[0]
  const shown = real ?? render
  const note = shown.note && text(shown.note)
  const go = (to: number) => to >= 0 && to < spot.photos.length && setIndex(to)
  return (
    <PictureDialog label={name} close={close} onKey={(step) => go(index + step)}>
      {real && render ? (
        // The same way round in both languages: the line follows the finger.
        <div className="compare" dir="ltr" style={{ '--share': `${share}%`, '--ratio': real.width / real.height } as CSSProperties}>
          <LargePicture photo={real} alt={note ?? t.photoFrom(date(real.takenOn!))} />
          <LargePicture photo={render} alt={t.render} />
          <span className="line" aria-hidden="true" />
          <PhotoLabel photo={render} />
          <PhotoLabel photo={real} />
          <input type="range" min={0} max={100} value={share} onChange={(e) => setShare(Number(e.target.value))} aria-label={t.compareSlider} />
        </div>
      ) : <LargePicture photo={shown} alt={note ?? name} />}
      <div className="viewer-bar">
        <p><strong>{name}</strong> {!(real && render) && <PhotoLabel photo={shown} />} {note}</p>
        {spot.photos.length > 1 && (
          <>
            <button disabled={index === 0} onClick={() => go(index - 1)}>{t.before}</button>
            <label className="days"><span className="hidden">{t.photoDay}</span>
              <input type="range" min={0} max={spot.photos.length - 1} value={index} onChange={(e) => go(Number(e.target.value))} aria-valuetext={date(real!.takenOn!)} />
            </label>
            <span role="status">{date(real!.takenOn!)}</span>
            <button disabled={index === spot.photos.length - 1} onClick={() => go(index + 1)}>{t.after}</button>
          </>
        )}
        <button onClick={close}>{t.close}</button>
      </div>
    </PictureDialog>
  )
}

/** The same places as on the map, for those who can't or don't use it. */
export function Spots({ spots, open }: { spots: Spot[]; open: (spot: Spot) => void }) {
  const { t, text, number } = useLanguage()
  return (
    <section className="photos spots">
      <h2>{t.spots}</h2>
      <p className="muted">{t.spotsAbout}</p>
      <ul>
        {spots.map((s, i) => {
          const cover = s.photos.at(-1) ?? s.renders[0]
          return (
            <li key={i}>
              <button onClick={() => open(s)}>
                <img src={cover.smallUrl} alt="" width={cover.width} height={cover.height} loading="lazy" />
                <strong>{text(s.name)}</strong>
              </button>
              <p className="small muted">{[s.photos.length > 1 && t.spotDays(number(s.photos.length)), s.photos.length > 0 && s.renders.length > 0 && t.spotCompare].filter(Boolean).join(' · ')}</p>
            </li>
          )
        })}
      </ul>
    </section>
  )
}
