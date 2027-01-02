import { useEffect, useState } from 'react'
import type { InquiryType } from './types.ts'

const root = '/api/v1/public/projects/'

export type Loaded<T> = { state: 'loading' } | { state: 'ready'; data: T } | { state: 'notFound' } | { state: 'error'; retry: () => void }

/** Loads a project path built from the given segments, and reloads when they change. Without segments it loads nothing. */
export function useProjectData<T>(...segments: string[]): Loaded<T> {
  const url = root + segments.map(encodeURIComponent).join('/')
  const [attempt, setAttempt] = useState(0)
  const key = `${url}#${attempt}`
  const [result, setResult] = useState<{ key: string; value: Loaded<T> } | null>(null)

  useEffect(() => {
    if (url === root) return
    const abort = new AbortController()
    const finish = (value: Loaded<T>) => {
      if (!abort.signal.aborted) setResult({ key, value })
    }
    fetch(url, { signal: abort.signal })
      .then(async (r) => {
        if (r.status === 404) return finish({ state: 'notFound' })
        if (!r.ok) throw new Error(String(r.status))
        finish({ state: 'ready', data: (await r.json()) as T })
      })
      .catch(() => finish({ state: 'error', retry: () => setAttempt((n) => n + 1) }))
    return () => abort.abort()
  }, [url, key])

  // A result for an earlier address is never shown as if it belonged to this one.
  return result?.key === key ? result.value : { state: 'loading' }
}

export type InquiryInput = {
  submissionId: string
  type: InquiryType
  fullName: string
  phone: string
  message: string
  language: string
  buildingCode?: string
  unitNumber?: string
  /** The buyer's own list, if they send it along. */
  units?: { buildingCode: string; number: string }[]
  website: string
  /** A wish, for a visit only. */
  visitDay?: string | null
  visitTime?: string | null
}

export type InquiryResult = 'sent' | 'tooMany' | 'failed' | { errors: Record<string, string[]> }

export async function sendInquiry(slug: string, input: InquiryInput): Promise<InquiryResult> {
  try {
    const r = await fetch(`${root}${encodeURIComponent(slug)}/inquiries`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(input),
    })
    if (r.ok) return 'sent'
    if (r.status === 429) return 'tooMany'
    if (r.status === 400) {
      const errors = ((await r.json()) as { errors?: Record<string, string[]> }).errors
      if (errors) return { errors }
    }
    return 'failed'
  } catch {
    return 'failed'
  }
}

/** crypto.randomUUID is missing on plain http, such as testing from a phone on the local network. */
export function newId(): string {
  const b = crypto.getRandomValues(new Uint8Array(16))
  b[6] = (b[6] & 0x0f) | 0x40
  b[8] = (b[8] & 0x3f) | 0x80
  const hex = [...b].map((x) => x.toString(16).padStart(2, '0')).join('')
  return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, '$1-$2-$3-$4-$5')
}
