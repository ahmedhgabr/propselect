#!/bin/bash
# Runs in the backup container. One encrypted file holds the database and the app's encryption keys:
# without those keys, a restored database cannot read any saved Odoo key.
set -euo pipefail
umask 077

sql() { /opt/mssql-tools18/bin/sqlcmd -C -S sql -U sa -b -h -1 -Q "$1"; }
encrypt() { openssl enc -aes-256-cbc -pbkdf2 -iter 600000 -salt -pass env:BACKUP_PASSPHRASE; }
decrypt() { openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 -pass env:BACKUP_PASSPHRASE; }
clear_work() { rm -rf /work/database.bak /work/keys; }

# SQL Server writes the plain file itself, so it needs this folder. Only the two containers can see it.
prepare() { chown 10001:0 /work; chmod 770 /work; clear_work; }

backup() {
  local name part
  name="/backups/propselect-$(date -u +%Y%m%d-%H%M%S).tar.enc"
  part="$name.part"
  prepare
  sql "BACKUP DATABASE PropSelect TO DISK = N'/work/database.bak' WITH CHECKSUM, INIT; RESTORE VERIFYONLY FROM DISK = N'/work/database.bak' WITH CHECKSUM;"
  tar -C / -c work/database.bak keys | encrypt > "$part"
  clear_work
  decrypt < "$part" | tar -t | grep '^keys/key-' > /dev/null || { echo "The encryption keys are missing from the backup." >&2; return 1; }
  mv "$part" "$name"
  touch /state/success
  chmod 755 /state; chmod 644 /state/success
  find /backups -name 'propselect-*.tar.enc' -mtime "+$BACKUP_KEEP_DAYS" -delete
  find /backups -name '*.part' -mmin +60 -delete
  echo "Backup made: $name"
}

restore() {
  local file="/backups/$(basename "$1")"
  prepare
  decrypt < "$file" | tar -C /work --strip-components=0 --no-same-owner -x
  mv /work/work/database.bak /work/database.bak && rmdir /work/work
  chown 10001:0 /work/database.bak
  sql "IF DB_ID('PropSelect') IS NOT NULL ALTER DATABASE PropSelect SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
       RESTORE DATABASE PropSelect FROM DISK = N'/work/database.bak' WITH REPLACE, CHECKSUM; ALTER DATABASE PropSelect SET MULTI_USER;"
  # Keys made since the backup stay: they do no harm, and something may still need them.
  cp /work/keys/* /keys/
  chown -R 1654:1654 /keys
  clear_work
  echo "Restored $file. Now run: docker compose up -d"
}

case "${1:-}" in
  loop)
    while true; do
      # A process of its own: inside a function called with "||", bash would carry on after errors.
      if /bin/bash "$0" now; then sleep "$((BACKUP_EVERY_HOURS * 3600))"; else
        echo "BACKUP FAILED. Trying again in a minute." >&2
        sleep 60
      fi
    done ;;
  now) backup ;;
  restore) restore "${2:?Name the backup file}" ;;
  *) echo "Use: loop, now or restore FILE" >&2; exit 2 ;;
esac
