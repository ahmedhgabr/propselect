# Decisions

**Approved** means agreed with the founder. **Chosen** means picked during implementation and open to change.

| # | Decision | Status | Reason |
|---|---|---|---|
| 1 | Buyer pages before sign-in and admin | Approved | Gives something to show developers soonest |
| 2 | Image-first masterplan with drawn shapes; SVG element picking added in Milestone 4 | Approved | Works with any file |
| 3 | Arabic and English from the start | Approved | Costly to add later |
| 4 | Modular monolith, .NET 10, SQL Server, React | Approved | Fits the founder's skills and a small team |
| 5 | No Contracts project, MediatR or FluentValidation | Approved | Little benefit at this size; MediatR has commercial licensing |
| 6 | One `Inquiries` table instead of Customers, Inquiries and Leads | Approved | Split only when a real workflow needs it |
| 7 | Minimal API endpoints instead of controllers | Chosen | Four endpoints; less code |
| 8 | `react-zoom-pan-pinch` for the masterplan | Chosen | MIT licence, no dependencies beyond React, handles pinch. Writing touch gestures ourselves is risky for little gain |
| 9 | Filters stored in the page address | Chosen | Filtered views can be shared and survive the back button |
| 10 | Prices shown only for available units | Chosen | **Confirm with developers.** Some may want sold prices visible |
| 11 | Unit numbers unique per building, not per project | Chosen | "101" commonly repeats. **Confirm with real unit lists** |
| 12 | Western digits in both languages | Chosen | Matches unit numbers. **Confirm with buyers** |
| 13 | ASP.NET Core Identity with an HttpOnly cookie | Chosen | No tokens readable by scripts, and no outside service |
| 14 | Custom request header against forged requests | Chosen | Other sites cannot send it without permission we never give |
| 15 | Workspace in the address, membership read on every request | Chosen | Removing someone works at once; several tabs can use different workspaces |
| 16 | Without a workspace, queries return nothing | Chosen | A forgotten check hides data instead of exposing it |
| 17 | Application services use EF Core directly, without repositories | Chosen | Less code; the shared interface already limits what they reach |
| 18 | Project managers and viewers cannot see inquiries | Chosen | They hold buyers' personal details. **Confirm with developers** |
| 19 | Unit types are shared by all projects in a workspace | Chosen | **Confirm with real unit lists** |
| 20 | Anyone can create a workspace | Chosen | Fine for development. **Decide before the pilot** whether to restrict it |
| 21 | ClosedXML for reading and writing Excel | Chosen | MIT licence, handles both directions |
| 22 | Importing repeats the comparison and must match the preview | Chosen | No uploaded file or half-finished import is stored, and nothing unseen is saved |
| 23 | One problem stops the whole import | Chosen | Avoids a project left half updated |
| 24 | Import never deletes units | Chosen | A filtered or partial file must not remove inventory. The preview counts missing units |
| 25 | Import does not create buildings, floors or unit types | Chosen | A typing mistake would create a wrong building. **Confirm with real unit lists** |
| 26 | Each workspace's administrators choose who can import, and how much | Approved | Developers divide this work differently. Import can go further than the person's role on screen |
| 27 | A number like `120,5` is refused | Chosen | It could mean 120.5 or 1205 |
| 28 | Uploaded drawings are stored in SQL Server | Chosen | One backup and no extra service. Move to object storage if files grow |
| 29 | SkiaSharp processes pictures | Chosen | MIT licence. ImageSharp needs a paid licence for many companies |
| 30 | Our own SVG cleaner with a list of what is allowed | Chosen | A list of what is forbidden always misses something |
| 31 | People who manage projects edit and publish the plan | Chosen | The plan is part of the project. Excel import access does not affect it. **Confirm** |
| 32 | PDF drawings are refused for now | Replaced by 45 | Good conversion needs a large extra component. **Ask the first customers what files they have** |
| 33 | Both of Odoo's APIs are supported | Chosen | JSON-2 needs Odoo 19, and many companies run older versions. **Ask the first customers which version and hosting they use** |
| 34 | A table in SQL Server is the queue | Chosen | It is saved in the same transaction as the inquiry and needs no extra service |
| 35 | Leads arrive without a salesperson | Chosen | Otherwise they would all belong to the technical user. **Confirm with a sales team** |
| 36 | Sending again never changes an existing lead | Chosen | The sales team's edits matter more |
| 37 | Inquiries from before the connection are not sent | Chosen | They may already be in Odoo, entered by hand. **Confirm** |
| 38 | Only owners and administrators manage the Odoo connection | Chosen | It gives access to another system |
| 39 | Containers on one Linux server, with any SMTP service | Chosen | Works with any hosting company. **Confirm where to host and which email service** |
| 40 | Creating a workspace needs a code during the pilot | Chosen | Each workspace can publish pages on our domain. `Accounts:OpenRegistration` changes it |
| 41 | Invitations are only emailed, never shown to the inviter | Chosen | Otherwise an administrator could confirm an address that is not theirs |
| 42 | Buyers' details are kept until the developer sets a period or deletes them | Chosen | The developer decides how long, and must be able to. **Confirm the default with a lawyer** |
| 43 | SQL Server Express in production | Chosen | Free, up to 10 GB. Developer edition is not licensed for production |
| 44 | The database and encryption keys are backed up together, encrypted, every 6 hours for 14 days | Chosen | Neither is useful without the other. At most 6 hours of work can be lost |
| 45 | PDFs are turned into drawings in the browser with pdf.js | Chosen | Apache-2.0. The server never has to open a PDF, a common way to attack servers. The page looks exactly as in the PDF, and outlines can still be picked |
| 46 | A copied building shape is independent of its original | Chosen | Correcting one building must not move others |
| 47 | A floor plan belongs to the unit type and has no draft | Chosen | One upload covers every unit of the type. Unlike a masterplan there is nothing to finish before showing it |
| 48 | WhatsApp is a link beside the inquiry form, with one number per project | Chosen | The form stays first because only its inquiries are recorded and reach Odoo. Projects often have different sales teams |
| 49 | Photos come after the map on the project page | Chosen | Choosing a building is the point of the page. **Confirm with the first customer** |
| 50 | Logos are shown on white | Chosen | Most are made for white paper, and the bar can have any colour |
| 51 | One brand per workspace, managed by owners and administrators | Chosen | It changes all public pages of the company at once |
| 52 | The API adds link previews to the page, without rendering the app on the server | Chosen | Previews need only a few lines of text and a picture |
| 53 | Link previews are in Arabic unless the link says otherwise | Chosen | Most apps don't say which language the reader wants, and Egypt comes first. **Confirm** |
