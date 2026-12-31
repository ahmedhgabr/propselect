import { useState } from 'react'
import { brandStyle } from '../brand.ts'
import { send, useLoad } from './api.ts'
import { DrawingUpload } from './DrawingUpload.tsx'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'

type Brand = { logoFileId: string | null; color: string | null }
const standard = '#15242e'

export function BrandAdmin() {
  const { a } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<Brand>(`${w.api}/brand`)
  return (
    <>
      <PageHead title={a.brand} />
      {load.data ? <Editor brand={load.data} reload={load.reload} /> : <Pending load={load} />}
    </>
  )
}

function Editor({ brand, reload }: { brand: Brand; reload: () => void }) {
  const { a, t } = useAdmin()
  const w = useWorkspace()
  const [color, setColor] = useState(brand.color ?? standard)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ text: string; bad: boolean } | null>(null)
  const say = (text: string, bad = false) => setMessage(text ? { text, bad } : null)
  const logo = brand.logoFileId && `${w.api}/brand/logo/${brand.logoFileId}`

  async function change(method: string, path: string, body?: unknown) {
    setBusy(true)
    const r = await send(method, `${w.api}/brand${path}`, body)
    setBusy(false)
    say(r.ok ? a.saved : failureText(r, a), !r.ok)
    if (r.ok) reload()
    return r.ok
  }
  return (
    <div className="brand-admin">
      <p>{a.brandIntro}</p>
      {message && <p className={message.bad ? 'error' : 'note'} role={message.bad ? 'alert' : 'status'}>{message.text}</p>}
      <section>
        <h2>{a.logo}</h2>
        <p className="muted small">{a.logoHint}</p>
        <div className="form-actions">
          <DrawingUpload url={`${w.api}/brand/logo`} label={logo ? a.logoReplace : a.logoUpload} plain pageQuestion={a.planPage} pictureOnly disabled={busy} say={say}
            done={() => {
              setMessage((m) => m ?? { text: a.saved, bad: false })
              reload()
            }} />
          {logo && <button className="button plain" disabled={busy} onClick={() => void change('DELETE', '/logo')}>{a.logoRemove}</button>}
        </div>
      </section>
      <section>
        <h2>{a.mainColor}</h2>
        <p className="muted small">{a.mainColorHint}</p>
        <div className="form-actions">
          <label className="color"><input type="color" value={color} onChange={(e) => setColor(e.target.value)} /><span>{a.chooseColor}</span> <bdi dir="ltr">{color}</bdi></label>
          <button className="button" disabled={busy || color === (brand.color ?? standard)} onClick={() => void change('PUT', '', { color })}>{a.saveColor}</button>
          {brand.color && <button className="button plain" disabled={busy} onClick={() => void change('PUT', '', { color: null }).then((ok) => ok && setColor(standard))}>{a.standardColor}</button>}
        </div>
      </section>
      <section>
        <h2 id="brand-preview">{a.brandPreview}</h2>
        <div className="brand-preview" role="group" aria-labelledby="brand-preview" style={color === standard ? undefined : brandStyle(color)}>
          <div className="top"><nav>{logo && <img className="logo" src={logo} alt={w.name} />}<span>{a.exampleProject}</span></nav></div>
          <div><span className="button">{t.send}</span></div>
        </div>
      </section>
    </div>
  )
}
