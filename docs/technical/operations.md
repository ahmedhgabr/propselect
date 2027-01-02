# Operations

Everything runs on one Linux server with Docker: 2 CPUs, 4 GB of memory and 40 GB of disk are a sensible start.

| Container | Does |
|---|---|
| `proxy` | Caddy. Gets and renews the HTTPS certificate. The only one reachable from outside |
| `app` | API and web app |
| `migrate` | Updates the database before each new version, then stops |
| `sql` | SQL Server Express, on a network without internet access |
| `backup` | Encrypted backup every 6 hours, kept 14 days |

## Install

1. Point the domain's DNS at the server and open ports 80 and 443. Nothing else needs to be open except your own SSH access.
2. Get SMTP details from an email service, and set up SPF, DKIM and DMARC for the sending domain. Without them, password emails land in spam.
3. On the server:

   ```bash
   git clone https://github.com/ahmedhgabr/propselect.git && cd propselect/deploy
   ```

   ```bash
   cp .env.example .env && chmod 600 .env
   ```

4. Fill in `.env`. **Keep a copy somewhere else**: without its `BACKUP_PASSPHRASE` no backup can be opened.
5. Start it:

   ```bash
   docker compose up -d --build
   ```

6. Open `https://YOUR-DOMAIN/health`. It should say `Healthy` within a minute or two.
7. Create your workspace at `https://YOUR-DOMAIN/register#CODE`. Pilot customers get the same link. Change `REGISTRATION_CODE` in `.env` and run step 5 again to stop an old one.

If `app` does not start, `docker compose logs app` lists the settings that are missing or unsafe.

## Developers' own web addresses

Nothing to set up for each one. The developer enters the address on the project's page, adds the `CNAME` record shown there, and presses "Check the address". Caddy gets the certificate on the first visit.

- The address must lead straight to this server. Behind a service that hides it, such as Cloudflare's proxy, the check fails.
- A name without a part in front, such as `company.com`, usually can't have a `CNAME`. Use an `A` record with this server's address.
- After moving to a new server, ask developers with an `A` record to change it.
- A developer who stops should remove the DNS record too, and clear the address on the project's page.

## Update

```bash
docker compose exec backup /bin/bash /backup.sh now
```

```bash
git pull && docker compose up -d --build
```

Visitors wait a few seconds meanwhile. To go back after a bad update, check out the earlier version, restore the backup from just before it, and start again.

Update the base images and the server itself every month:

```bash
docker compose build --pull && docker compose pull --ignore-buildable && docker compose up -d
```

## Backups

Files are in `deploy/backups`. Each holds the database **and** the keys that unlock saved Odoo keys, encrypted with `BACKUP_PASSPHRASE`.

**Copy them off the server every day.** This is not set up for you, because it depends on where you want them. A backup on the same disk does not survive losing the server. For example, from another machine:

```bash
rsync -a USER@SERVER:propselect/deploy/backups/ propselect-backups/
```

### Restore

On the same server or a new one with the same `.env`, with the file in `deploy/backups`:

```bash
docker compose stop app backup
```

```bash
docker compose run --rm backup restore propselect-DATE.tar.enc
```

```bash
docker compose up -d
```

This replaces the current database. Inquiries deleted since the backup come back: delete them again. Practise this on a spare machine before the first customer, and every few months.

## Monitoring

Have an outside service open `/health` every few minutes and tell you when it is not `200`.

| Check | Unhealthy means | Look at |
|---|---|---|
| `database` | Unreachable, or not updated | `docker compose logs sql migrate` |
| `odooSender` | Leads have not been processed for 10 minutes | `docker compose logs app` |
| `backup` | No successful backup for 26 hours | `docker compose logs backup` |

It does not cover a single customer's broken Odoo connection, which shows in their workspace, or emails that fail. Look for those in the log now and then, along with the disk:

```bash
docker compose logs app --since 24h | grep -E '"LogLevel":"(Error|Critical)"'
```

```bash
df -h /
```

## If something leaks

| Leaked | Do |
|---|---|
| `.env` or the server | Change every password in it, at the email service too. Delete the `keys` volume's files and restart: everyone signs in again and enters their Odoo key again. Ask customers to revoke their Odoo keys |
| A backup and its passphrase | The same. The backup holds buyers' details, so see [privacy](privacy.md) |
| `REGISTRATION_CODE` | Change it. Check the workspaces that were created |
| Someone's password | They use "Forgot your password?", which ends all other sessions |

SQL Server's administrator password is set only when the database is first created. To change it later, use `ALTER LOGIN sa` in `sqlcmd` as well as `.env`.

## Before the first customer

- [ ] Legal advice on [privacy](privacy.md)
- [ ] Server, domain and email service, with SPF, DKIM and DMARC
- [ ] Backups copied off the server every day, and one restored on another machine
- [ ] An outside monitor on `/health`
- [ ] Server updates installed automatically, SSH with keys only
- [ ] One full round with a real phone: register, publish, send an inquiry, find it in Odoo
