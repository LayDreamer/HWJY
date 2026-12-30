import type { TokenInfo } from '/@/api/admin/data-contracts'
import { Local } from '/@/utils/storage'

export const adminTokenInfoKey = 'admin-token-info'
type StoredLogin = TokenInfo & { loginBatch?: string }

// Client-side correlation only. Authorization and organization checks remain on the server.
// Keep the original decimal digits of long IDs, including JSON numeric claims.
export function principal(token?: string | null) {
  if (!token) return ''
  try {
    const body = atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))
    const uid = body.match(/"uid"\s*:\s*"?(\d+)"?/)?.[1]
    const tenant = body.match(/"ti"\s*:\s*"?(\d+)"?/)?.[1]
    return uid ? [tenant, uid].join('/') : ''
  } catch {
    return ''
  }
}

export function loginScope(info: StoredLogin | null = Local.get(adminTokenInfoKey)): string {
  if (!info?.accessToken) return ''
  // Legacy storage without a batch is valid only for that exact credential.
  return info.loginBatch ? [info.loginBatch, principal(info.accessToken)].join(':') : info.accessToken
}

export function onLoginChange(check: () => void) {
  const changed = (event: StorageEvent) => {
    if (event.key === null || event.key === Local.getKey(adminTokenInfoKey)) check()
  }
  window.addEventListener('storage', changed)
  return () => window.removeEventListener('storage', changed)
}
