import { useLanguage } from '../i18n/language.ts'
import type { Offer } from '../search.ts'

/** The payment plan that fits what a buyer can pay. */
export function OfferLine({ offer, currency }: { offer: Offer; currency: string }) {
  const { t, money } = useLanguage()
  return (
    <span className="offer small">
      {t.planTitle(offer.plan.downPaymentPercent, offer.plan.years)}: {t.offer(money(offer.down, currency), money(offer.quarterly, currency), money(offer.quarterly / 3, currency))}
    </span>
  )
}
