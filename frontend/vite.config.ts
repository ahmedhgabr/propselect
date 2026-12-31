import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'

/** Fonts, character maps and picture decoders that the PDF reader loads by name, only when a file needs them. */
function pdfParts(): Plugin {
  const root = join(import.meta.dirname, 'node_modules/pdfjs-dist')
  const files = ['cmaps', 'standard_fonts', 'wasm'].flatMap((dir) => readdirSync(join(root, dir)).map((name) => `${dir}/${name}`))
    .filter((name) => !name.endsWith('.wasm') && !name.includes('quickjs')) // Not used: see pdf.ts.
  return {
    name: 'pdf-parts',
    configureServer(server) {
      server.middlewares.use('/pdfjs', (request, response, next) => {
        const name = request.url?.slice(1).split('?')[0] ?? ''
        if (!files.includes(name)) return next()
        response.setHeader('Content-Type', name.endsWith('.js') ? 'text/javascript' : 'application/octet-stream')
        response.end(readFileSync(join(root, name)))
      })
    },
    generateBundle() {
      for (const name of files) this.emitFile({ type: 'asset', fileName: `pdfjs/${name}`, source: readFileSync(join(root, name)) })
    },
  }
}

export default defineConfig({
  plugins: [react(), pdfParts()],
  server: { proxy: { '/api': 'http://localhost:5154' } },
})
