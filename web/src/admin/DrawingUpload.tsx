import { useState } from 'react'
import type { Pdf } from '../masterplan/pdf.ts'
import { send, type Failure } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import { PdfPages } from './PdfPages.tsx'

const maxBytes = 20_000_000
const maxPdfBytes = 100_000_000 // Read in the browser and never sent, so only the computer's memory limits it.

type Props = {
  /** Where the file is sent. */
  url: string
  rowVersion?: string
  label: string
  plain: boolean
  say: (text: string, bad?: boolean) => void
  done: () => void
  disabled?: boolean
  /** Asked when a PDF has several pages. */
  pageQuestion: string
  /** For drawings where nothing has to be picked: a PDF page becomes a plain picture. */
  pictureOnly?: boolean
}

/** A button that uploads a drawing. PDFs are turned into one here first. */
export function DrawingUpload({ url, rowVersion, label, plain, say, done, disabled, pageQuestion, pictureOnly = false }: Props) {
  const { a } = useAdmin()
  const [busy, setBusy] = useState<'pdf' | 'upload' | null>(null)
  const [pdf, setPdf] = useState<Pdf | null>(null)
  const reason = (f: Failure) => {
    const code = f.errors?.file?.[0] ?? (f.status === 413 ? 'tooLarge' : undefined)
    return code ? (a.planErrors[code] ?? a.errors.failed) : failureText(f, a)
  }
  async function choose(input: HTMLInputElement) {
    const file = input.files?.[0]
    input.value = ''
    if (!file) return
    say('')
    // Decided by content, like on the server. Some programs save files under the wrong name.
    if ((await file.slice(0, 1024).text()).includes('%PDF-')) return openPdf(file)
    if (file.size > maxBytes) return say(a.planErrors.tooLarge, true)
    await upload(file)
  }
  const pdfFailed = (e: unknown) => {
    setBusy(null)
    const code = e instanceof Error && 'code' in e ? String(e.code) : ''
    say(a.planErrors[code] ?? a.errors.failed, true)
  }
  async function openPdf(file: File) {
    if (file.size > maxPdfBytes) return say(a.planErrors.pdfTooLarge, true)
    setBusy('pdf')
    try {
      // Loaded only now, because most people never need it.
      const opened = await (await import('../masterplan/pdf.ts')).openPdf(file)
      if (opened.pages > 1) setPdf(opened)
      else await convert(opened, 1)
    } catch (e) {
      pdfFailed(e)
    }
  }
  async function convert(opened: Pdf, page: number) {
    setPdf(null)
    try {
      const { file, outlines } = await opened.convert(page, pictureOnly)
      await upload(file, !pictureOnly && outlines === 0)
    } catch (e) {
      pdfFailed(e)
    } finally {
      opened.close()
    }
  }
  async function upload(file: File, noOutlines = false) {
    const data = new FormData()
    data.set('file', file)
    if (rowVersion) data.set('rowVersion', rowVersion)
    setBusy('upload')
    const r = await send<{ partsLeftOut: boolean; shapesRemoved?: boolean }>('POST', url, data)
    setBusy(null)
    if (!r.ok) {
      say(r.code === 'changed' ? a.planChanged : reason(r), true)
      if (r.code === 'changed') done()
      return
    }
    say([noOutlines && a.pdfNoOutlines, r.data.partsLeftOut && a.planPartsLeftOut, r.data.shapesRemoved && a.planShapesRemoved].filter(Boolean).join(' '))
    done()
  }
  return <>
    <label className={`button file${plain ? ' plain' : ''}${busy || disabled ? ' busy' : ''}`}>
      {busy === 'pdf' ? a.pdfReading : busy ? a.planUploading : label}
      <input type="file" accept=".pdf,.svg,.png,.jpg,.jpeg,.webp" disabled={!!busy || disabled} onChange={(e) => void choose(e.currentTarget)} />
    </label>
    {pdf && <PdfPages pdf={pdf} title={pageQuestion} choose={(page) => void convert(pdf, page)} close={() => {
      pdf.close()
      setPdf(null)
      setBusy(null)
    }} />}
  </>
}
