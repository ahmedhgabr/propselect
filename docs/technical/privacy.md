# Privacy

What the software does with personal details, for you, your customers and a lawyer. **This is not legal advice.**

## What is stored

| Whose | What | Where | How long |
|---|---|---|---|
| Buyer | Name, phone, message, language, what they asked about, when | Database, and the developer's Odoo if connected | Until the developer deletes it, or the period they set has passed |
| Buyer | A note the team wrote about the request | Database | Goes with the request |
| Developer's staff | Name, email, hashed password | Database | No automatic end. No screen to delete an account yet |
| Developer's staff | Which units they hold, until when, and a note the team wrote | Database | Until the unit is released or sold |
| Broker | Name, email, hashed password, WhatsApp number, and which units they asked for | Database | Number and asks until they are removed |
| Developer's staff | Who changed what | Change history | No automatic end |
| Invited person | Email address | Database | Until they join, or 7 days, plus up to an hour |
| Everyone above | All of it | Encrypted backups | 14 days on the server. **Your own copies: as long as you keep them** |

- Buyers' network addresses are used to limit requests, in memory only. The proxy writes one to its log only when a request fails. Logs are overwritten as they grow.
- There is no tracking, no advertising and no analytics. The only cookie keeps staff signed in.
- The email service sees staff addresses. It never gets buyers' details: alerts, reservation reminders and brokers' asks name only the project, building and unit.

## What buyers see

Under the form: which company receives their details, that they are used only to answer the request, and a link to the company's privacy policy if one was entered. **A developer who uses the details for anything else must say so in their policy, and this sentence would then be wrong.**

A project can also show a WhatsApp button. It is an ordinary link: WhatsApp learns nothing until the buyer presses it, and UnitScene stores nothing about it, except that a named link counts how often it was pressed. From then on the chat is between the buyer, the developer and WhatsApp.

A developer can share named links, one for each ad or channel. A request stores which link it came through. Visits are not counted, and the page keeps the code only in its address.

A developer can let brokers share their own links. The request goes to the developer with the broker's name. If the developer also lets the broker see buyers, the sentence under the form names the broker, and the broker sees only requests sent after that.

Units that a buyer saves stay in their browser. The developer sees them only if the buyer sends them with a request, and a shared link names the units, not the person.

Uploaded photos lose their hidden data, such as the place where a phone took them, before they are stored.

## When a buyer asks

- **What do you have about me?** The developer finds it under Inquiries, by name or phone number. That includes the team's own notes.
- **Delete it.** An owner or administrator deletes the inquiry. It disappears from backups after 14 days. A lead in Odoo must be deleted there.

## Questions for a lawyer

1. Egypt's Personal Data Protection Law (No. 151 of 2020) and its executive regulations: is UnitScene a processor and the developer the controller? Which registrations, licences or permits do both need?
2. May the data be hosted outside Egypt, and what does that require? This may decide where to host.
3. Is the sentence under the form enough, or is a consent checkbox needed?
4. Which period should be the default for deleting inquiries? Today there is none.
5. What must the contract with developers say about processing, helpers such as hosting and email, and deletion when they leave?
6. Who must be told about a leak, and how fast?
7. UnitScene needs its own terms and privacy policy. There is no page for them yet.
