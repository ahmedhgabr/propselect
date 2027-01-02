# Decisions

**Approved** means agreed with the founder. **Chosen** means picked during implementation and open to change.

| # | Decision | Status | Reason |
|---|---|---|---|
| 1 | Buyer pages before sign-in and admin | Approved | Gives something to show developers soonest |
| 2 | Image-first masterplan with drawn shapes; picking SVG elements added later | Approved | Works with any file |
| 3 | Arabic and English from the start | Approved | Costly to add later |
| 4 | Modular monolith, .NET 10, SQL Server, React | Approved | Fits a small team |
| 5 | No Contracts project, MediatR or FluentValidation | Approved | Little benefit at this size; MediatR has commercial licensing |
| 6 | One `Inquiries` table instead of Customers, Inquiries and Leads | Approved | Split only when a real workflow needs it |
| 7 | Minimal API endpoints instead of controllers | Chosen | Four endpoints; less code |
| 8 | `react-zoom-pan-pinch` for the masterplan | Chosen | MIT licence, no dependencies beyond React, handles pinch. Writing touch gestures ourselves is risky for little gain |
| 9 | Filters stored in the page address | Chosen | Filtered views can be shared and survive the back button |
| 10 | Prices shown only for available units | Chosen | |
| 11 | Unit numbers unique per building, not per project | Chosen | "101" commonly repeats. |
| 12 | Western digits in both languages | Chosen | Matches unit numbers. |
| 13 | ASP.NET Core Identity with an HttpOnly cookie | Chosen | No tokens readable by scripts, and no outside service |
| 14 | Custom request header against forged requests | Chosen | Other sites cannot send it without permission we never give |
| 15 | Workspace in the address, membership read on every request | Chosen | Removing someone works at once; several tabs can use different workspaces |
| 16 | Without a workspace, queries return nothing | Chosen | A forgotten check hides data instead of exposing it |
| 17 | Application services use EF Core directly, without repositories | Chosen | Less code; the shared interface already limits what they reach |
| 18 | Project managers and viewers cannot see inquiries | Chosen | They hold buyers' personal details. |
| 19 | ~~Unit types are shared by all projects in a workspace~~ | Replaced by 62 | |
| 20 | Anyone can create a workspace | Chosen | Fine for development. |
| 21 | ClosedXML for reading and writing Excel | Chosen | MIT licence, handles both directions |
| 22 | Importing repeats the comparison and must match the preview | Chosen | No uploaded file or half-finished import is stored, and nothing unseen is saved |
| 23 | One problem stops the whole import | Chosen | Avoids a project left half updated |
| 24 | Import never deletes units | Chosen | A filtered or partial file must not remove inventory. The preview counts missing units |
| 25 | Import does not create buildings, floors or unit types | Chosen | A typing mistake would create a wrong building. |
| 26 | Each workspace's administrators choose who can import, and how much | Approved | Developers divide this work differently. Import can go further than the person's role on screen |
| 27 | A number like `120,5` is refused | Chosen | It could mean 120.5 or 1205 |
| 28 | Uploaded drawings are stored in SQL Server | Chosen | One backup and no extra service. Move to object storage if files grow |
| 29 | SkiaSharp processes pictures | Chosen | MIT licence. ImageSharp needs a paid licence for many companies |
| 30 | Our own SVG cleaner with a list of what is allowed | Chosen | A list of what is forbidden always misses something |
| 31 | People who manage projects edit and publish the plan | Chosen | The plan is part of the project. Excel import access does not affect it. |
| 32 | PDF drawings are refused for now | Replaced by 45 | Good conversion needs a large extra component. |
| 33 | Both of Odoo's APIs are supported | Chosen | JSON-2 needs Odoo 19, and many companies run older versions. |
| 34 | A table in SQL Server is the queue | Chosen | It is saved in the same transaction as the inquiry and needs no extra service |
| 35 | Leads arrive without a salesperson | Chosen | Otherwise they would all belong to the technical user. |
| 36 | Sending again never changes an existing lead | Chosen | The sales team's edits matter more |
| 37 | Inquiries from before the connection are not sent | Chosen | They may already be in Odoo, entered by hand. |
| 38 | Only owners and administrators manage the Odoo connection | Chosen | It gives access to another system |
| 39 | Containers on one Linux server, with any SMTP service | Chosen | Works with any hosting company. |
| 40 | Creating a workspace needs a code during the pilot | Chosen | Each workspace can publish pages on our domain. `Accounts:OpenRegistration` changes it |
| 41 | Invitations are only emailed, never shown to the inviter | Chosen | Otherwise an administrator could confirm an address that is not theirs |
| 42 | Buyers' details are kept until the developer sets a period or deletes them | Chosen | The developer decides how long, and must be able to. |
| 43 | SQL Server Express in production | Chosen | Free, up to 10 GB. Developer edition is not licensed for production |
| 44 | The database and encryption keys are backed up together, encrypted, every 6 hours for 14 days | Chosen | Neither is useful without the other. At most 6 hours of work can be lost |
| 45 | PDFs are turned into drawings in the browser with pdf.js | Chosen | Apache-2.0. The server never has to open a PDF, a common way to attack servers. The page looks exactly as in the PDF, and outlines can still be picked |
| 46 | A copied building shape is independent of its original | Chosen | Correcting one building must not move others |
| 47 | A floor plan belongs to the unit type and has no draft | Chosen | One upload covers every unit of the type. Unlike a masterplan there is nothing to finish before showing it |
| 48 | WhatsApp is a link beside the inquiry form, with one number per project | Chosen | The form stays first because only its inquiries are recorded and reach Odoo. Projects often have different sales teams |
| 49 | Photos come after the map on the project page | Chosen | Choosing a building is the point of the page. |
| 50 | Logos are shown on white | Chosen | Most are made for white paper, and the bar can have any colour |
| 51 | One brand per workspace, managed by owners and administrators | Chosen | It changes all public pages of the company at once |
| 52 | The API adds link previews to the page, without rendering the app on the server | Chosen | Previews need only a few lines of text and a picture |
| 53 | Link previews are in Arabic unless the link says otherwise | Chosen | Most apps don't say which language the reader wants, and Egypt comes first. |
| 54 | Buildings in pictures are found by colour, in the browser, one click at a time | Chosen | No extra component or server work, and a person sees every result. Finding all at once would also find lawns and logos |
| 55 | Buildings can be created while marking the plan | Chosen | Large projects have hundreds, and entering them first and marking them later is double work |
| 56 | Buildings without units stay visible to buyers | Approved | The form says so when the project is already published |
| 57 | Zones are only a name on each building, and the project chooses the word for them | Approved | Developers say zone, group or phase, and many projects have none. A zone exists while a building has it, so there is nothing else to manage |
| 58 | The browser draws zone borders around the buildings; only adjusted ones are stored | Approved | Nobody has to draw them, and they are right again after every new or moved building |
| 59 | An adjusted border is never changed by the system | Approved | The person's version counts until they choose “Back to automatic” |
| 60 | On plans with small buildings, the first click brings the zone closer | Chosen | A building of a few pixels is easy to miss. Keyboards and the list go straight to the building |
| 61 | Renaming a zone to another zone's name is refused | Chosen | It would join the two, and that can't be undone. Circling the buildings joins them on purpose |
| 62 | Unit types belong to one project | Approved | “Type A” means something else in every project |
| 63 | Room areas are typed in, and need not add up to the unit's area | Approved | Walls and shared areas count in the unit's area. Buyers are told so |
| 64 | A floor's drawing has no draft, only shown or hidden | Chosen | One floor is quick to finish, and a mistake affects one floor |
| 65 | Matches are suggested when a floor is copied, and a person confirms them | Approved | Numbering differs between buildings, and a wrong match would show a buyer the wrong flat |
| 66 | A floor that already has a drawing is never chosen for copying by itself | Chosen | Copying replaces it |
| 67 | The project page loads all units and searches them in the browser | Chosen | Every change of a filter shows at once. The list is small once compressed, also for thousands of units |
| 68 | A project search starts with available units only; a building's list starts with all | Chosen | A search is for something to buy, and the building page also shows how full the building is. The choice is carried between them |
| 69 | A maximum price leaves out units whose price is not shown | Chosen | They may be over the buyer's budget, and a reserved unit's price is not public |
| 70 | Owners get inquiry emails; others only when chosen | Chosen | Somebody must hear about the first request. An administrator chooses per person on the Team page |
| 71 | On phones, the contact bar hides while the inquiry form is on screen | Chosen | It would cover the form and repeat its buttons |
| 72 | A payment plan is for the main prices or has its own price list | Approved | A plan's prices are not always a percentage of each other. Existing plans stay on the main prices |
| 73 | Two plans of a project can't have the same down payment and years | Chosen | Buyers and Excel headings tell them apart by these two |
| 74 | A search by budget shows the cheapest plan that fits, at that plan's price | Chosen | One line per unit stays readable. The unit's page has all plans |
| 75 | A quarterly instalment counts as a third of it each month | Approved | People think in months; the contract is quarterly |
| 76 | Every picture says "Real photo" with its date, or "Render" | Approved | A render must never pass for the finished building |
| 77 | Delivery is a quarter and a year per building, finishing is per unit | Approved | Buildings are handed over as a whole; finishing can differ inside one |
| 78 | Construction progress has no percentage, only dated photos | Chosen | A photo can be checked by eye, a percentage can't |
| 79 | Old photos have no label until someone chooses one | Chosen | Guessing could call a render real |
| 80 | A buyer's saved units stay in their browser, with no account | Approved | Nothing to sign up for, and no personal data to keep |
| 81 | A shared list names units only | Approved | Whoever opens it sees today's prices, not old ones |
| 82 | The offer is a page the browser prints, not a PDF made by the server | Chosen | Arabic prints correctly on every device, and nothing has to be stored |
| 83 | Only available units have an offer to print | Chosen | The others have no price to offer |
| 84 | Nobody is told automatically when a unit is released | Approved | The team sees who asked and contacts them. Closing the request takes the buyer off the list |
| 85 | A visit has a wished day and time of day, not a booking | Approved | The sales team confirms the time |
| 86 | The map is a link, not a map on the page | Chosen | An embedded map would send buyers' data to its maker and slow the page down |
| 87 | A reservation never ends by itself | Approved | The salesperson is reminded, and a person decides |
| 88 | Any other status ends the reservation, also from Excel | Chosen | The import preview counts the held units it would free |
| 89 | A named link's code is random | Chosen | Buyers would see a name such as "low budget campaign" in the address |
| 90 | A link that is switched off still opens the project | Approved | Printed and shared links keep working, with the sales team's number |
| 91 | A broker is a member with one permission of their own | Chosen | Nothing built for the team can open to them by mistake |
| 92 | Five separate switches per broker and project | Approved | Any combination must be possible. Three start on, and two start off: asking for reservations and seeing buyers |
| 93 | A broker sees a buyer only if the form named the broker | Chosen | Buyers must know who receives their number. Turning the switch on later doesn't reveal older requests |
| 94 | A broker's request for a unit holds nothing | Approved | Otherwise a broker could block units. The sales team reserves it |
| 95 | One source is in charge of prices and availability in each project | Approved | Two places to edit the same price would disagree |
| 96 | A person checks the first reading from Odoo, and every new unit after it | Chosen | A wrong matching would otherwise reach buyers at once |
| 97 | Odoo records with a problem are skipped, while Excel refuses the whole file | Chosen | A file can be corrected and chosen again. One odd record in Odoo would stop every reading |
| 98 | Price changes leave reserved and sold units alone | Chosen | Their price was already agreed with a buyer |
| 99 | A planned price change uses the prices of its day | Chosen | Prices may be edited in between, and those edits must count |
| 100 | The overview uses list prices | Approved | Final sale prices aren't recorded |
| 101 | Requests that reached Odoo are followed up there | Approved | Two places for the same work would disagree |
| 102 | The team's notes on requests stay out of the change history | Chosen | They may describe a buyer, and must disappear with the request |
| 103 | Websites that may embed a project are named one by one | Chosen | Otherwise anyone could put the page inside a misleading one |
| 104 | A developer's own address shows only that project, without sign-in | Chosen | People shouldn't type passwords at addresses we don't control |
| 105 | An own address works after its DNS leads here | Chosen | Naming an address proves nothing, and two developers can't both have it |
| 106 | A preview link is a random key in the address, and can be replaced | Chosen | The developer's partners have no account. It shows nothing that publishing would not |
| 107 | Online sheets are read by a link that anyone can open | Chosen | It needs no account or approval from Google or Microsoft. Customers are told to keep buyers' details out of that sheet |
| 108 | Another system sends its whole list every time | Chosen | Missing units can be reported, and a lost message repairs itself with the next one |
| 109 | A key opens one project and is saved only as a hash | Chosen | A leak reaches as little as possible |
| 110 | A source stops when its price or status columns change | Chosen | An empty column would otherwise turn every price into "on request" |
| 111 | Copying floor drawings suggests only buildings with the same unit numbers and types | Chosen | The others are listed with the reason, and a person chooses them. A wrong match would show a buyer the wrong flat |
| 112 | The Excel template uses building names nobody has, such as “Example building” | Chosen | A row left in by mistake can't change a real unit |
