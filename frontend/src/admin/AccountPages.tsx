import { useEffect, useState, type ReactNode } from 'react'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { send, useLoad, type Result } from './api.ts'
import { Form, type Field } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useSession, useTitle } from './session.ts'
import { TopBar } from './Shell.tsx'
import type { Role } from './types.ts'

const root = '/api/v1/account'

function Card({ title, children }: { title: string; children: ReactNode }) {
  useTitle(title)
  return <><TopBar /><main className="card"><h1>{title}</h1>{children}</main></>
}

export function LoginPage() {
  const { a, lang } = useAdmin()
  const { account, refresh } = useSession()
  const [params] = useSearchParams()
  const next = params.get('next') ?? ''
  // Only follow addresses inside this app.
  if (account) return <Navigate to={/^\/w\/[\w/-]+$/.test(next) ? next : '/w'} replace />
  return (
    <Card title={a.signIn}>
      <Form submitLabel={a.signIn} submit={(v) => send('POST', `${root}/login`, { ...v, language: lang })} done={refresh} fields={[
        { name: 'email', label: a.email, type: 'email', dir: 'ltr', autoComplete: 'username' },
        { name: 'password', label: a.password, type: 'password', dir: 'ltr', autoComplete: 'current-password' },
      ]} />
      <p><Link to="/forgot">{a.forgot}</Link></p>
      <p>{a.noAccount} <Link to="/register">{a.createWorkspace}</Link></p>
    </Card>
  )
}

export function RegisterPage() {
  const { a, t, lang } = useAdmin()
  const { account, refresh } = useSession()
  const [code] = useState(() => location.hash.slice(1)) // From the link we give to pilot customers.
  const [waiting, setWaiting] = useState(false)
  const options = useLoad<{ codeNeeded: boolean }>(`${root}/options`)
  if (account) return <Navigate to="/w" replace />
  if (waiting) return <Card title={a.checkEmail}><p>{a.checkEmailText}</p><p><Link to="/login">{a.signIn}</Link></p></Card>
  if (!options.data) return options.failure ? <Card title={t.errorTitle}><p>{t.errorText}</p><button className="button" onClick={options.reload}>{t.retry}</button></Card> : <main className="notice" role="status">{t.loading}</main>
  if (options.data.codeNeeded && !code) return <Card title={a.closedTitle}><p>{a.errors.registrationClosed}</p><p>{a.haveAccount} <Link to="/login">{a.signIn}</Link></p></Card>
  return (
    <Card title={a.createWorkspace}>
      <Form submitLabel={a.createWorkspace} submit={(v) => send<{ confirmEmail: boolean }>('POST', `${root}/register`, { ...v, code, language: lang })} done={(d) => d.confirmEmail ? setWaiting(true) : refresh()} fields={[
        { name: 'workspaceName', label: a.companyName, autoComplete: 'organization' },
        { name: 'fullName', label: a.yourName, autoComplete: 'name' },
        { name: 'email', label: a.email, type: 'email', dir: 'ltr', autoComplete: 'username' },
        { name: 'password', label: a.newPassword, type: 'password', dir: 'ltr', autoComplete: 'new-password', hint: a.passwordHint },
      ]} />
      <p>{a.haveAccount} <Link to="/login">{a.signIn}</Link></p>
    </Card>
  )
}

type Preview = { workspaceName: string; email: string; role: Role; hasAccount: boolean }

export function JoinPage() {
  const { a, t } = useAdmin()
  const { refresh } = useSession()
  const navigate = useNavigate()
  // The secret is after the #, which browsers never send to a server.
  const [token] = useState(() => location.hash.slice(1))
  const [preview, setPreview] = useState<Result<Preview> | null>(null)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    let current = true
    void send<Preview>('POST', `${root}/invitation`, { token }).then((r) => {
      if (current) setPreview(r)
    })
    return () => {
      current = false
    }
  }, [token, attempt])

  if (!preview) return <main className="notice" role="status">{t.loading}</main>
  if (!preview.ok)
    return preview.status === 404
      ? <Card title={a.inviteGone}><p>{a.inviteGoneText}</p></Card>
      : <Card title={t.errorTitle}><p>{preview.status === 429 ? a.errors.tooMany : t.errorText}</p><button className="button" onClick={() => setAttempt((n) => n + 1)}>{t.retry}</button></Card>

  const p = preview.data
  const fields: Field[] = p.hasAccount
    ? [{ name: 'password', label: a.password, type: 'password', dir: 'ltr', autoComplete: 'current-password' }]
    : [
        { name: 'fullName', label: a.yourName, autoComplete: 'name' },
        { name: 'password', label: a.newPassword, type: 'password', dir: 'ltr', autoComplete: 'new-password', hint: a.passwordHint },
      ]
  return (
    <Card title={a.joinTitle(p.workspaceName)}>
      <p>{a.joinText(p.email, a.roles[p.role])}</p>
      {p.hasAccount && <p>{a.joinExisting}</p>}
      <Form submitLabel={a.join} fields={fields} submit={(v) => send('POST', `${root}/invitation/accept`, { token, ...v })} done={() => {
        void navigate('/w', { replace: true })
        refresh()
      }} />
    </Card>
  )
}

export function ForgotPage() {
  const { a, lang } = useAdmin()
  const [sent, setSent] = useState(false)
  return (
    <Card title={a.forgotTitle}>
      {sent ? <p role="status">{a.forgotSent}</p> : (
        <Form submitLabel={a.sendLink} submit={(v) => send('POST', `${root}/password/forgot`, { ...v, language: lang })} done={() => setSent(true)}
          fields={[{ name: 'email', label: a.email, type: 'email', dir: 'ltr', autoComplete: 'username' }]} />
      )}
      <p><Link to="/login">{a.signIn}</Link></p>
    </Card>
  )
}

export const ResetPage = () => <EmailLinkPage kind="reset" />
export const ConfirmPage = () => <EmailLinkPage kind="confirm" />

/** Both emailed links ask for a password: a new one, or the one chosen when registering. */
function EmailLinkPage({ kind }: { kind: 'reset' | 'confirm' }) {
  const { a } = useAdmin()
  const { refresh } = useSession()
  const navigate = useNavigate()
  const [token] = useState(() => location.hash.slice(1))
  const [gone, setGone] = useState(false)
  if (gone) return <Card title={a.linkGone}><p>{kind === 'reset' ? a.resetGoneText : a.confirmGoneText}</p><p><Link to={kind === 'reset' ? '/forgot' : '/login'}>{kind === 'reset' ? a.forgotTitle : a.signIn}</Link></p></Card>
  const field: Field = { name: 'password', type: 'password', dir: 'ltr', ...(kind === 'reset' ? { label: a.newPassword, autoComplete: 'new-password', hint: a.passwordHint } : { label: a.password, autoComplete: 'current-password' }) }
  return (
    <Card title={kind === 'reset' ? a.forgotTitle : a.confirmTitle}>
      {kind === 'confirm' && <p>{a.confirmText}</p>}
      <Form submitLabel={kind === 'reset' ? a.save : a.confirmEmail} fields={[field]}
        submit={async (v) => {
          const r = await send('POST', `${root}/${kind === 'reset' ? 'password/reset' : 'confirm'}`, { token, ...v })
          if (!r.ok && r.status === 404) setGone(true)
          return r
        }}
        done={() => {
          void navigate('/w', { replace: true })
          refresh()
        }} />
      {kind === 'confirm' && <p><Link to="/forgot">{a.forgot}</Link></p>}
    </Card>
  )
}
