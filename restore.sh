#!/bin/sh
# Replaces the live data with a backup: ./restore.sh finance-2026-12-25.db
set -eu
cd "$(dirname "$0")"
file=$(basename "${1:?Give the name of a file in the backups folder.}")
inside() { docker compose run --rm --no-deps -T --entrypoint sh app -c "$1" restore "$file"; }

inside 'test -f "/backups/$1"' || { echo "There is no backups/$file."; exit 1; }
docker compose stop app
# The data being replaced is kept in the data volume, under before-restore.
inside 'set -e; cd /data; rm -rf before-restore; mkdir before-restore
        for f in finance.db finance.db-wal finance.db-shm; do [ ! -f "$f" ] || mv "$f" before-restore/; done
        cp "/backups/$1" finance.db'
docker compose up -d app
echo "Restored $file."
