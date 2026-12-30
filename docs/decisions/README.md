# Decisions

**Approved** means agreed with the founder. **Chosen** means picked during implementation and open to change.

| # | Decision | Status | Reason |
|---|---|---|---|
| 1 | Buyer pages before sign-in and admin | Approved | Gives something to show developers soonest |
| 2 | Image-first masterplan with drawn shapes; SVG element picking later | Approved | Works with any file |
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
