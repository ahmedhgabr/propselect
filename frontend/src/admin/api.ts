import { useCallback, useEffect, useState } from 'react'

export type Failure = { ok: false; status: number; code?: string; errors?: Record<string, string[]> }
export type Result<T> = { ok: true; data: T } | Failure

export const signedOutEvent = 'propselect:signed-out'
export const inquiriesChangedEvent = 'propselect:inquiries-changed'

export async function send<T = unknown>(method: string, url: string, body?: unknown): Promise<Result<T>> {
  const isForm = body instanceof FormData
  try {
    const r = await fetch(url, {
      method,
      // The custom header proves the request came from our own page.
      headers: { 'X-PropSelect': '1', ...(body === undefined || isForm ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    })
    const text = await r.text()
    const data = text && r.headers.get('Content-Type')?.includes('json') ? JSON.parse(text) : undefined
    if (r.ok) return { ok: true, data: data as T }
    if (r.status === 401) window.dispatchEvent(new Event(signedOutEvent))
    return { ok: false, status: r.status, code: data?.code, errors: data?.errors }
  } catch {
    return { ok: false, status: 0 }
  }
}

export type Load<T> = { data: T | null; failure: Failure | null; reload: () => void }

/** Loads a URL. Reloading keeps the old data on screen until the new data arrives. */
export function useLoad<T>(url: string): Load<T> {
  const [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<{ url: string; value: Result<T> } | null>(null)
  useEffect(() => {
    let current = true
    void send<T>('GET', url).then((value) => {
      if (current) setResult({ url, value })
    })
    return () => {
      current = false
    }
  }, [url, attempt])
  const reload = useCallback(() => setAttempt((n) => n + 1), [])
  const value = result?.url === url ? result.value : null
  return { data: value?.ok ? value.data : null, failure: value && !value.ok ? value : null, reload }
}
