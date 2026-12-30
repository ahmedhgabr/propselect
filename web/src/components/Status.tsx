import type { Loaded } from '../api/client.ts'
import { useLanguage } from '../i18n/language.ts'

export function NotFound() {
  const { t } = useLanguage()
  return (
    <main className="notice">
      <h1>{t.notFoundTitle}</h1>
      <p>{t.notFoundText}</p>
    </main>
  )
}

/** Shown in place of a page whose data is not ready. */
export function PageStatus({ result }: { result: Exclude<Loaded<unknown>, { state: 'ready' }> }) {
  const { t } = useLanguage()
  if (result.state === 'notFound') return <NotFound />
  if (result.state === 'loading') return <main className="notice" role="status">{t.loading}</main>
  return (
    <main className="notice" role="alert">
      <h1>{t.errorTitle}</h1>
      <p>{t.errorText}</p>
      <button className="button" onClick={result.retry}>{t.retry}</button>
    </main>
  )
}
