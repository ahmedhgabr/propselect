# Threat model

This is our own review. No outside security test has been done.

## What needs protecting

1. Buyers' names, phone numbers and messages
2. Customers' Odoo keys, which open another company's system
3. The separation between competing developers
4. Prices and availability, which must be correct and only change by permission
5. Our domain's reputation

## Who might attack

Bots, a competitor with a workspace of their own, a customer's current or former employee, and someone who gets hold of the server, a backup or an email account.

## Threats and answers

| Threat | Answer |
|---|---|
| Reading or changing another workspace's data | Workspace from the signed-in membership, a permission check in each use case, a filter on every query, and `TenantId` in every foreign key. Tested by role and across workspaces |
| Seeing unpublished projects or hidden prices | One route for anonymous requests, which needs a published project or the project's own preview key |
| Putting a project inside a misleading page | `frame-ancestors` names only the websites the developer chose. Team pages can never be embedded |
| Using a developer's own address to get passwords or other projects | It serves that one project. The workspace, sign-in and other projects aren't there |
| Making us collect certificates for names pointed at us | The proxy asks the app first, which knows only checked addresses |
| Guessing passwords | 10 characters or more, a lock after five wrong ones, 20 attempts a minute per address |
| Stealing a session | `HttpOnly`, `Secure` and `SameSite` cookies, HTTPS only, a content security policy. A new password ends all sessions |
| Taking over an account through email | Links work for 2 hours, a password link once. Built from a fixed address, with the secret after `#`. Confirming also needs the password |
| Registering someone else's address | Unusable without their mailbox |
| Finding out who has an account | "Forgot password" always answers the same. Registering does reveal it, see below |
| Using our email to send spam | One message a minute per person and purpose. Workspace names are stripped of links and shortened |
| Forged requests from other sites | `SameSite` cookies and a header that other sites cannot send |
| Scripts in names, messages or drawings | React escapes text. SVGs are cleaned against a list of what is allowed, opened in a sandbox and shown as images. PDFs are read only in the uploader's own browser, and what comes out is cleaned like any SVG |
| Harmful uploads | Content is checked, not the file name. Photos and logos go through the same checks as drawings. Size, dimensions and unpacked size are limited |
| Reaching our own network through an Odoo address or a sheet's link | Private addresses are refused at the moment of connecting, `https` only. Odoo may not redirect. Sheets may, because Google does, and each step is checked the same way |
| A leaked key of a developer's system | It is random, shown once, saved only as a hash and opens one project's units: no buyers, no reading. New units still wait for a person. A new key ends it at once |
| Fake inquiries | A limit per address and a hidden field for bots. Inquiries can be deleted |
| Avoiding limits with invented addresses | Only our proxy's word about the visitor is believed. A whole IPv6 network counts as one visitor |
| Fake developer pages on our domain | Creating a workspace needs a code |
| A stolen database file | Odoo keys are encrypted with keys kept elsewhere, passwords are hashed. **Buyers' details are readable** |
| A stolen backup | Encrypted |
| A flaw in the app | Its database account cannot change tables. The container is read-only, without root or extra privileges |
| Losing the server | Encrypted backups and a tested restore, once they are copied elsewhere |
| Someone denies a change | A change history for each workspace, without buyers' details |
| Secrets in logs | Addresses, links, keys and buyers' details are never logged |

## Accepted risks

| Risk | Why, and when to look again |
|---|---|
| No two-step sign-in | Few accounts at first. Add it before larger customers, or as soon as one asks |
| Registering tells whether an email has an account | Only people with the code can ask |
| Someone who has the server has everything | True of any single server. Limit who has access |
| Encryption keys are plain files on the server's disk | Protected by the server's own access. A cloud key service would be better once the hosting is chosen |
| A large attack can take the site offline | Put a protection service in front if it happens |
| Someone who knows an address can keep its account locked | "Forgot your password?" unlocks it |
| A removed member may have copied data before | Nothing technical prevents it |
| Traffic between the app and its database uses a certificate that is not checked | Both are on one private network on one machine |
| A developer's own address keeps working while its DNS leads here, also after they sell the domain | It shows only their published project. They can remove it at any time |
| A preview key is part of an address, so it can be passed on | It shows nothing that publishing would not, and can be replaced. It is never logged |
