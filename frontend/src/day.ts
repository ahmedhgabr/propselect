/** A day such as 2026-12-31 in the visitor's own time zone. */
export function dayFromNow(days = 0): string {
  const d = new Date()
  d.setDate(d.getDate() + days)
  return [d.getFullYear(), d.getMonth() + 1, d.getDate()].map((n) => String(n).padStart(2, '0')).join('-')
}
