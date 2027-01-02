import { useAdmin } from './messages.ts'
import type { ImportField, ProjectDetails } from './types.ts'

export function usePlanName(project: ProjectDetails) {
  const { a, t } = useAdmin()
  return (id?: string | null) => {
    const plan = project.paymentPlans.find((x) => x.id === id)
    return plan ? a.planPrice(t.planTitle(plan.downPaymentPercent, plan.years)) : a.importFields.planPrice
  }
}

/** Every field a list can fill, in the order people think of them. A plan's price is written "planPrice:id". */
export function useFieldChoices(project: ProjectDetails) {
  const { a, text } = useAdmin()
  const planName = usePlanName(project)
  const fields: ImportField[] = ['building', 'number', 'price', 'status', 'floor', 'type', 'area', 'bedrooms', 'bathrooms', 'finishing', ...(project.zoneWord ? ['zone' as const] : [])]
  return [
    ...fields.map((f) => ({ value: f as string, label: f === 'zone' ? text(project.zoneWord!) : a.importFields[f] })),
    ...project.paymentPlans.filter((p) => p.pricedUnits !== null).map((p) => ({ value: `planPrice:${p.id}`, label: planName(p.id) })),
  ]
}

export const choiceOf = (field: string | null, planId: string | null) => (field === null ? '' : planId ? `${field}:${planId}` : field)
export const fromChoice = (choice: string) => {
  const [field, planId] = choice.split(':')
  return { field: field || null, planId: planId ?? null }
}
