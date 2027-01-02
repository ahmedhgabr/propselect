import { useEffect } from 'react'
import { useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom'

/**
 * The code of the named link that a buyer came through, such as an ad's or a broker's. It decides who answers on WhatsApp.
 * It lives in the page address and, until the page is closed, here. Nothing is stored on the buyer's device.
 */
const known = new Map<string, string>()

function useRemembered(name: 'via' | 'preview'): string | null {
  const { slug = '' } = useParams()
  const given = useSearchParams()[0].get(name)
  const key = `${name} ${slug}`
  if (given) known.set(key, given)
  return known.get(key) ?? null
}

export const useVia = () => useRemembered('via')

/** The key of a private preview link. It is never part of an address that the page offers to share. */
export const usePreview = () => useRemembered('preview')

/** Puts the codes back into the address after moving to another page, so that whoever copies the address shares the same link. */
export function KeepVia() {
  const via = useVia()
  const preview = usePreview()
  const { pathname, search, hash } = useLocation()
  const navigate = useNavigate()
  useEffect(() => {
    const params = new URLSearchParams(search)
    const before = params.toString()
    if (via) params.set('via', via)
    if (preview) params.set('preview', preview)
    if (params.toString() === before) return
    void navigate(`${pathname}?${params}${hash}`, { replace: true, preventScrollReset: true })
  }, [via, preview, pathname, search, hash, navigate])
  return null
}

/** The address to share: of this page without the rest of its query, which may hold a buyer's filters, or the given one. */
export function useSharedUrl(url?: string): string {
  const via = useVia()
  const full = new URL(url ?? window.location.pathname, window.location.origin)
  if (via) full.searchParams.set('via', via)
  return full.href
}

/** A project's whole address, on the developer's own domain if that works. */
export const publicAddress = (slug: string, domain: string | null) => `${domain ? `https://${domain}` : window.location.origin}/p/${slug}`

/** A named link's whole address. */
export const viaAddress = (slug: string, code: string, domain: string | null) => `${publicAddress(slug, domain)}?via=${code}`
