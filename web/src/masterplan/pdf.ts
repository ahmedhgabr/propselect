import { AnnotationMode, getDocument, GlobalWorkerOptions, OPS, PasswordException, Util, VerbosityLevel, type PDFDocumentProxy, type PDFPageProxy } from 'pdfjs-dist/legacy/build/pdf.mjs'
import workerUrl from 'pdfjs-dist/legacy/build/pdf.worker.min.mjs?url'
import { area, type Point } from './outline.ts'

/**
 * Turns a page of a PDF into a drawing the server accepts. This happens in the browser of the person who uploads,
 * so our server never opens a PDF. The page becomes a picture, and its closed outlines are laid over it unseen.
 * A click can then pick a building, as in an SVG.
 */
GlobalWorkerOptions.workerSrc = workerUrl

const longSide = 4000 // The largest picture the server keeps.
const maxFile = 4_800_000 // The server takes SVGs up to 5 MB.
const maxOutlines = 8000
const maxOutlineText = 1_200_000

export class PdfProblem extends Error {
  readonly code: string
  constructor(code: string) {
    super(code)
    this.code = code
  }
}

export type Pdf = { pages: number; show: (page: number, canvas: HTMLCanvasElement) => Promise<void>; convert: (page: number, pictureOnly?: boolean) => Promise<{ file: File; outlines: number }>; close: () => void }

export async function openPdf(file: File): Promise<Pdf> {
  const task = getDocument({
    data: new Uint8Array(await file.arrayBuffer()),
    cMapUrl: '/pdfjs/cmaps/',
    standardFontDataUrl: '/pdfjs/standard_fonts/',
    wasmUrl: '/pdfjs/wasm/',
    verbosity: VerbosityLevel.ERRORS,
    useWasm: false, // Our security policy blocks WebAssembly. The plain decoders are slower but do the same.
  })
  let pdf: PDFDocumentProxy
  try {
    pdf = await task.promise
  } catch (e) {
    void task.destroy()
    throw new PdfProblem(e instanceof PasswordException ? 'pdfLocked' : 'pdfUnreadable')
  }
  return {
    pages: pdf.numPages,
    show: async (n, canvas) => draw(await pdf.getPage(n), canvas, 1000),
    convert: async (n, pictureOnly) => {
      try {
        return await convert(pdf, await pdf.getPage(n), file.name, pictureOnly)
      } catch (e) {
        throw e instanceof PdfProblem ? e : new PdfProblem('pdfUnreadable')
      }
    },
    close: () => void task.destroy(),
  }
}

const sized = (page: PDFPageProxy, side: number) => {
  const { width, height } = page.getViewport({ scale: 1 })
  return page.getViewport({ scale: side / Math.max(width, height) })
}

async function draw(page: PDFPageProxy, canvas: HTMLCanvasElement, side: number) {
  const viewport = sized(page, side)
  canvas.width = Math.max(1, Math.round(viewport.width))
  canvas.height = Math.max(1, Math.round(viewport.height))
  // Comments and stamps are left out: a reviewer's notes are not meant for buyers.
  await page.render({ canvas, viewport, annotationMode: AnnotationMode.DISABLE }).promise
}

async function convert(pdf: PDFDocumentProxy, page: PDFPageProxy, name: string, pictureOnly = false) {
  const canvas = document.createElement('canvas')
  await draw(page, canvas, longSide)
  const outlines = pictureOnly ? [] : await outlinesOf(pdf, page)
  const base = name.replace(/\.pdf$/i, '')
  const shapes = outlines.map((d) => `<polygon points="${d}"/>`).join('')
  const picture = await compress(canvas, outlines.length ? ((maxFile - shapes.length) * 3) / 4 : 19_000_000)
  canvas.width = canvas.height = 0 // Gives the memory back at once.
  const extension = picture.blob.type.split('/')[1]
  if (!outlines.length) return { file: new File([picture.blob], `${base}.${extension}`, { type: picture.blob.type }), outlines: 0 }
  const { width, height } = sized(page, longSide)
  const [w, h] = [Math.round(width), Math.round(height)]
  // Fully transparent, but still there to be clicked. "none" would not be.
  const svg = [`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}"><image width="${w}" height="${h}" href="`, await toDataUrl(picture.blob), `"/><g fill="#fff" fill-opacity="0">${shapes}</g></svg>`]
  return { file: new File(svg, `${base}.svg`, { type: 'image/svg+xml' }), outlines: outlines.length }
}

/** Lowers the quality, then the size, only as far as needed. */
async function compress(canvas: HTMLCanvasElement, maxBytes: number) {
  let from = canvas
  for (;;) {
    for (const quality of [0.9, 0.8, 0.65]) {
      let blob = await toBlob(from, 'image/webp', quality)
      if (blob?.type !== 'image/webp') blob = await toBlob(from, 'image/jpeg', quality) // Safari cannot write WebP.
      if (!blob) throw new PdfProblem('pdfUnreadable')
      if (blob.size <= maxBytes) return { blob }
    }
    const smaller = document.createElement('canvas')
    smaller.width = Math.round(from.width * 0.75)
    smaller.height = Math.round(from.height * 0.75)
    smaller.getContext('2d')!.drawImage(from, 0, 0, smaller.width, smaller.height)
    from = smaller
  }
}

const toBlob = (canvas: HTMLCanvasElement, type: string, quality: number) => new Promise<Blob | null>((done) => canvas.toBlob(done, type, quality))

const toDataUrl = (blob: Blob) => new Promise<string>((done, fail) => {
  const reader = new FileReader()
  reader.onload = () => done(reader.result as string)
  reader.onerror = () => fail(reader.error)
  reader.readAsDataURL(blob)
})

type Matrix = number[]

/** Every closed outline on the page that could be a building, in drawing order, as whole pixels of the picture. */
async function outlinesOf(pdf: PDFDocumentProxy, page: PDFPageProxy): Promise<string[]> {
  const viewport = sized(page, longSide)
  const [w, h] = [viewport.width, viewport.height]
  const { fnArray, argsArray } = await page.getOperatorList({ annotationMode: AnnotationMode.DISABLE })
  const layers = await pdf.getOptionalContentConfig()
  const found = new Map<string, { size: number; order: number }>()

  let matrix: Matrix = viewport.transform
  const saved: Matrix[] = []
  const visible: boolean[] = []
  for (let i = 0; i < fnArray.length; i++) {
    const args = argsArray[i]
    switch (fnArray[i]) {
      case OPS.save:
      case OPS.beginGroup:
        saved.push(matrix)
        break
      case OPS.restore:
      case OPS.endGroup:
      case OPS.paintFormXObjectEnd:
        matrix = saved.pop() ?? matrix
        break
      case OPS.transform:
        matrix = Util.transform(matrix, args)
        break
      case OPS.paintFormXObjectBegin:
        saved.push(matrix)
        if (args[0]) matrix = Util.transform(matrix, args[0])
        break
      case OPS.beginMarkedContent:
        visible.push(true)
        break
      case OPS.beginMarkedContentProps:
        visible.push(args[0] !== 'OC' || layers.isVisible(args[1]))
        break
      case OPS.endMarkedContent:
        visible.pop()
        break
      case OPS.constructPath: {
        const [paint, [path]] = args as [number, [ArrayLike<number> | null]]
        // A path that only limits other drawing is not something people see.
        if (!path || paint === OPS.endPath || visible.includes(false)) break
        const filled = paint !== OPS.stroke && paint !== OPS.closeStroke
        for (const { points, closed } of partsOf(path, matrix)) {
          if (!closed && !filled && paint !== OPS.closeStroke) continue
          const size = area(points.map((p) => ({ x: p.x / w, y: p.y / h })))
          if (size < 0.00002 || size > 0.4) continue // The editor ignores these too: specks, text and backgrounds.
          if (points.every((p) => p.x < 0 || p.x > w || p.y < 0 || p.y > h)) continue
          const text = points.map((p) => `${p.x},${p.y}`).join(' ')
          found.delete(text) // Filled and then outlined: keep the one on top.
          found.set(text, { size, order: i })
        }
      }
    }
  }
  // On a very detailed plan the smallest ones are details such as cars and trees.
  let room = maxOutlineText
  return [...found].sort((a, b) => b[1].size - a[1].size).slice(0, maxOutlines).filter(([text]) => (room -= text.length + 22) > 0)
    .sort((a, b) => a[1].order - b[1].order).map(([text]) => text)
}

/** Splits a path into its separate outlines and turns curves into short lines. */
function partsOf(path: ArrayLike<number>, m: Matrix) {
  const parts: { points: Point[]; closed: boolean }[] = []
  let points: Point[] = []
  let from: Point = { x: 0, y: 0 }
  const place = (p: Point) => ({ x: Math.round(m[0] * p.x + m[2] * p.y + m[4]), y: Math.round(m[1] * p.x + m[3] * p.y + m[5]) })
  const add = (p: Point) => {
    const q = place(p)
    const last = points[points.length - 1]
    if (!last || last.x !== q.x || last.y !== q.y) points.push(q)
  }
  const end = (closed: boolean) => {
    const [first, last] = [points[0], points[points.length - 1]]
    if (points.length > 3 && first.x === last.x && first.y === last.y) {
      points.pop()
      closed = true
    }
    if (points.length >= 3) parts.push({ points, closed })
    points = []
  }
  let start = from
  const next = (i: number) => ({ x: path[i], y: path[i + 1] })
  for (let i = 0; i < path.length;) {
    // The numbers are pdf.js's own: move, line, curve, quadratic curve, close.
    switch (path[i++]) {
      case 0:
        end(false)
        start = from = next(i)
        add(from)
        i += 2
        break
      case 1:
        if (!points.length) add(from)
        from = next(i)
        add(from)
        i += 2
        break
      case 2: {
        const [a, b, c, d] = [from, next(i), next(i + 2), next(i + 4)]
        if (!points.length) add(from)
        for (let s = 1; s <= 8; s++) {
          const [t, u] = [s / 8, 1 - s / 8]
          const at = (k: 'x' | 'y') => u * u * u * a[k] + 3 * u * u * t * b[k] + 3 * u * t * t * c[k] + t * t * t * d[k]
          add({ x: at('x'), y: at('y') })
        }
        from = d
        i += 6
        break
      }
      case 3: {
        const [a, b, c] = [from, next(i), next(i + 2)]
        if (!points.length) add(from)
        for (let s = 1; s <= 8; s++) {
          const [t, u] = [s / 8, 1 - s / 8]
          add({ x: u * u * a.x + 2 * u * t * b.x + t * t * c.x, y: u * u * a.y + 2 * u * t * b.y + t * t * c.y })
        }
        from = c
        i += 4
        break
      }
      case 4:
        end(true)
        from = start
        break
      default:
        return parts // Unknown to us, so what follows cannot be read either.
    }
  }
  end(false)
  return parts
}
