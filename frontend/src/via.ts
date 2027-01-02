import { useEffect } from 'react'
import { useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom'

/**
 * The code of the named link that a buyer came through, such as an ad's or a broker's. It decides who answers on WhatsApp.
 * It lives in the page address and, until the page is closed, here. Nothing is stored on the buyer's device.
 */
const known = new Map<string, string>()

function remember(slug: string, given: string | null): string | null {
  if (given) known.set(slug, given)
  return known.get(slug) ?? null
}

export function useVia(): string | null {
  const { slug = '' } = useParams()
  const [params] = useSearchParams()
  return remember(slug, params.get('via'))
}

/** Puts the code back into the address after moving to another page, so that whoever copies the address shares the same link. */
export function KeepVia() {
  const via = useVia()
  const { pathname, search, hash } = useLocation()
  const navigate = useNavigate()
  useEffect(() => {
    const params = new URLSearchParams(search)
    if (!via || params.get('via') === via) return
    params.set('via', via)
    void navigate(`${pathname}?${params}${hash}`, { replace: true, preventScrollReset: true })
  }, [via, pathname, search, hash, navigate])
  return null
}

/** The address to share: of this page without the rest of its query, which may hold a buyer's filters, or the given one. */
export function useSharedUrl(url?: string): string {
  const via = useVia()
  const full = new URL(url ?? window.location.pathname, window.location.origin)
  if (via) full.searchParams.set('via', via)
  return full.href
}

/** A named link's whole address. */
export const viaAddress = (slug: string, code: string) => `${window.location.origin}/p/${slug}?via=${code}`
