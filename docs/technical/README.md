# Technical guide

UnitScene is a .NET 10 API with SQL Server, and a React web app.

The code, the database and the settings keep the product's first name, PropSelect, so existing installations keep working. People who use the product only see UnitScene. Its colours and fonts are at the top of `frontend/src/admin/admin.css` and apply to the workspace only: buyer pages show the developer's brand.

## Where things are

| Folder | Contents |
|---|---|
| `frontend` | What people see: buyer pages, and management screens in `frontend/src/admin` |
| `backend` | The server: API, business rules, database and tests |
| `deploy` | Putting it online: server setup, backup and restore |
| `docs` | Guides and screenshots |

Inside `backend`:

| Folder | Contents |
|---|---|
| `src/PropSelect.Domain` | Business rules, no dependencies |
| `src/PropSelect.Application` | Use cases, public view models, interfaces |
| `src/PropSelect.Infrastructure` | SQL Server, migrations, sample data, Odoo, online sheets, email |
| `src/PropSelect.Api` | HTTP endpoints |
| `tests` | Tests of the rules, and of the API with a real database |

## Guides

[Architecture](architecture.md) · [Database](database.md) · [API](api.md) · [Decisions](decisions.md) · [Operations](operations.md) · [Security](security.md) · [Privacy](privacy.md)

## Run it

Needs the .NET 10 SDK, Node.js 22.13 or later and Docker.

1. Go to the `backend` folder, copy `.env.example` to `.env` and set a password in it. Then start SQL Server:

   ```bash
   docker compose up -d
   ```

2. In the same folder, start the API. The first run creates the database and sample project. If it cannot connect, SQL Server is still starting: wait a few seconds and repeat.

   ```bash
   set -a; . ./.env; set +a
   export ConnectionStrings__PropSelect="Server=127.0.0.1,14333;Database=PropSelect;User Id=sa;Password=$MSSQL_SA_PASSWORD;TrustServerCertificate=True"
   export DemoOwner__Email=demo@example.test
   export DemoOwner__Password='choose at least 10 characters'
   dotnet run --project src/PropSelect.Api --launch-profile http
   ```

   The two `DemoOwner` lines are optional. They create an account that can manage the sample project, in development only.

   Without Docker, use your own SQL Server: change the connection string and skip step 1.

   In PowerShell, set each variable with `$env:ConnectionStrings__PropSelect = "..."` instead.

3. In a second terminal, from the main folder, start the web app:

   ```bash
   cd frontend
   npm ci
   npm run dev
   ```

4. Open:
   - <http://localhost:5173> to sign in or create a workspace
   - <http://localhost:5173/p/sample-gardens> for the sample buyer page. Add `?lang=ar` or `?lang=en` to choose the language

## Test it

API tests need a real SQL Server. They create a temporary database and delete it afterwards. In `backend`:

```bash
export PROPSELECT_TEST_SQL="Server=127.0.0.1,14333;User Id=sa;Password=$MSSQL_SA_PASSWORD;TrustServerCertificate=True"
dotnet test
```

Tests of finding buildings in pictures need nothing else. In `frontend`:

```bash
npm test
```

## Put it online

See [operations](operations.md). Read the [threat model](security.md) and [privacy notes](privacy.md) first, and finish the [checklist](operations.md#before-the-first-customer) before you take in real customers or buyers' data.

## Known limits

- **Email needs a mail server** (`Email__Host`). Without one, in development, there is no password reset, addresses are not checked, and you pass on invitation links yourself.
- **There is no two-step sign-in**, and people cannot delete their own account.
- **Excel import adds and updates units, and the zones of buildings.** It can create missing buildings, floors and types after you confirm them, and units are never deleted. One file holds up to 5,000 units and 5 MB.
- **Zones have one level.** A zone can't contain other zones, and building codes stay unique in the whole project. An adjusted border is one shape without holes, and may cover a neighbour's if someone draws it that way.
- **Masterplans can be PDF, SVG, PNG, JPG or WebP**, up to 20 MB (SVG: 5 MB, PDF: 100 MB). One page of a PDF is used, as a picture, so it loses some sharpness when zoomed far in. In scanned PDFs and pictures, a click finds a building by its colour. This works best with flat colours and a picture at least 4,000 pixels wide; other buildings are drawn by hand. It has been tried with the drawings of one real project.
- **A building has no draft.** On a published project, buyers see a new building straight away, as “None available” until it has units. Its place on the plan appears when the plan is published.
- **WhatsApp chats stay in WhatsApp.** The button opens a chat with the project's sales number. UnitScene does not know whether the buyer wrote, so nothing appears under Inquiries or in Odoo.
- **A project has up to 12 photos**, JPG, PNG or WebP, without captions or video. Changes to photos, descriptions and branding are visible to buyers straight away.
- **Link previews work only in production**, where the API serves the pages. They are in Arabic unless the link ends in `?lang=en`. Apps such as WhatsApp keep a preview for days, so a change shows late. They have not been tried with the real apps.
- **Embedding, own web addresses and the check behind them work only in production**, for the same reason. Own addresses were tried with a local Caddy and test names, not with real DNS. In browsers that block storage inside other websites, saved units are forgotten when the page closes.
- **A private preview shows the project as it is now.** Anyone who has the link can open it until it is replaced or stopped.
- **Leads go to Odoo one way.** Changes made to a lead in Odoo do not come back, and inquiries from before the connection are not sent.
- **Units can be read from Odoo, but are never written to it.** A unit reserved here is not reserved in Odoo.
- **Online sheets were tried with a server of our own**, not with real links of Google Sheets, Excel Online or Dropbox. They are read by link, so a sheet must be open to anyone who has it.
- **The Odoo connection was tried with real Odoo 17 and 19 servers of our own**, not with Odoo Online or Odoo.sh. Versions 14 to 16 and 18 use the same calls as 17 but were not tried.
- **It runs on one server.** An update takes it offline for a few seconds, and a broken server means restoring a backup.
- **Unit types belong to one project.** Another project adds its own.
- **Each unit type has one floor plan and a list of rooms**, shown on all its units. A change is visible to buyers straight away. Rooms can't be imported from Excel.
- **A floor can have a drawing of its own**, where buyers pick a unit. It is hidden until someone shows it, and every change after that is visible straight away.
