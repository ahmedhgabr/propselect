/** What a developer's IT team needs to send units. In English only, like the names in it. Kept next to docs/technical/api.md. */
export const systemGuide = (origin: string) => `Send the full list of this project's units whenever something changes.

PUT ${origin}/api/v1/units
Authorization: Bearer YOUR_KEY
Content-Type: application/json

{
  "units": [
    {
      "building": "B1",
      "number": "101",
      "floor": 1,
      "type": "Apartment A",
      "area": 120.5,
      "bedrooms": 3,
      "bathrooms": 2,
      "price": 4500000,
      "status": "available",
      "finishing": "fullyFinished",
      "zone": "Phase 1",
      "planPrices": [{ "downPaymentPercent": 10, "years": 7, "price": 5200000 }]
    }
  ]
}

Only building and number are required. Building is the code or name used in the project.
Fields that no unit has stay as they are in the project.
If one unit has a price, a unit without one is shown as "price on request".
status: available, reserved, sold, notForSale
finishing: coreAndShell, semiFinished, fullyFinished
planPrices: only for payment plans with their own price list, found by down payment and years.
Send the same fields every time. Up to 5,000 units and 5 MB.

Answers
200: prices and statuses were updated.
202: received. Someone still has to check the units in the project.
Both list "problems" (units that were left out, and why), "newUnits" (waiting to be added by a person)
and "missing" (units in the project that your list doesn't have; they are never deleted).
400: the list can't be read. Nothing was changed.
401: the key is wrong or was replaced.
409: the price or status fields differ from the ones that were checked. Nothing was changed.
429: too many requests. Wait a minute.
`
