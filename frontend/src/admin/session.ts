import { createContext, use, useEffect, useLayoutEffect } from 'react'
import type { Account, Permission, WorkspaceItem } from './types.ts'

export type Session = { account: Account | null; loading: boolean; refresh: () => void; signOut: () => void }
export const SessionContext = createContext<Session | null>(null)
export function useSession(): Session {
  const session = use(SessionContext)
  if (!session) throw new Error('SessionContext is missing')
  return session
}

export const WorkspaceContext = createContext<WorkspaceItem | null>(null)
export function useWorkspace() {
  const workspace = use(WorkspaceContext)
  if (!workspace) throw new Error('WorkspaceContext is missing')
  return {
    ...workspace,
    api: `/api/v1/workspaces/${workspace.slug}`,
    home: `/w/${workspace.slug}`,
    /** Only decides what to show. The server checks every request itself. */
    can: (permission: Permission) => workspace.permissions.includes(permission),
  }
}

export function useTitle(title: string) {
  useEffect(() => {
    document.title = `${title} · UnitScene`
  }, [title])
}

/** Buyer pages belong to the developer, so our colours, fonts and icon are only there while the workspace is open. */
export function useUnitSceneLook() {
  useLayoutEffect(() => {
    const page = document.documentElement
    const icon = document.querySelector<HTMLLinkElement>('link[rel=icon]')
    const before = icon?.getAttribute('href')
    page.classList.add('workspace')
    icon?.setAttribute('href', '/unitscene/icon.svg')
    return () => {
      page.classList.remove('workspace')
      if (before) icon?.setAttribute('href', before)
    }
  }, [])
}
