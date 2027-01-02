import type { NearbyPlace } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'

export function LocationSection({ location, mapUrl, nearby }: { location: string; mapUrl: string | null; nearby: NearbyPlace[] }) {
  const { t, text, number } = useLanguage()
  return (
    <section className="photos location">
      <h2>{t.location}</h2>
      <p>{location}</p>
      {nearby.length > 0 && (
        <>
          <dl>{nearby.map((p, i) => <div key={i}><dt>{text({ en: p.nameEn, ar: p.nameAr })}</dt><dd>{t.minutes(number(p.minutes))}</dd></div>)}</dl>
          <p className="muted small">{t.nearbyNote}</p>
        </>
      )}
      {mapUrl && <a className="button outline" href={mapUrl} target="_blank" rel="noopener noreferrer">{t.openMap}</a>}
    </section>
  )
}
