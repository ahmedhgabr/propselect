import { useEffect, useRef, useState } from 'react'
import type { Pdf } from '../masterplan/pdf.ts'
import { Dialog } from './Form.tsx'
import { useAdmin } from './messages.ts'

/** Lets the person choose which page of a PDF to use. */
export function PdfPages({ pdf, title, choose, close }: { pdf: Pdf; title: string; choose: (page: number) => void; close: () => void }) {
  const { a, number } = useAdmin()
  const [page, setPage] = useState(1)
  const holder = useRef<HTMLDivElement>(null)
  const [state, setState] = useState<'loading' | 'shown' | 'failed'>('loading')
  useEffect(() => {
    let current = true
    // A canvas of its own for each page: two pages cannot be drawn on one at the same time.
    const canvas = document.createElement('canvas')
    pdf.show(page, canvas).then(() => {
      if (!current) return
      holder.current?.replaceChildren(canvas)
      setState('shown')
    }, () => current && setState('failed'))
    return () => {
      current = false
    }
  }, [pdf, page])
  const go = (n: number) => {
    setState('loading')
    setPage(n)
  }
  return (
    <Dialog title={title} onClose={close}>
      <div className={`pdf-page ${state}`} ref={holder} aria-hidden="true" />
      <div className="pdf-turn">
        <button type="button" className="button plain" disabled={page === 1} onClick={() => go(page - 1)}>{a.pdfPrevious}</button>
        <span role="status">{state === 'failed' ? a.planErrors.pdfUnreadable : a.pdfPage(number(page), number(pdf.pages))}</span>
        <button type="button" className="button plain" disabled={page === pdf.pages} onClick={() => go(page + 1)}>{a.pdfNext}</button>
      </div>
      <div className="form-actions">
        <button type="button" className="button" disabled={state === 'failed'} onClick={() => choose(page)}>{a.pdfUse}</button>
        <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
      </div>
    </Dialog>
  )
}
