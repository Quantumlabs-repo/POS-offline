#!/usr/bin/env bash
# YourPOS — DELETE the local DEVELOPMENT database (docs/DEVELOPMENT-DATABASE.md).
# DEVELOPMENT ONLY. Scope: exactly the dev compose project `yourpos-dev` and its named volume `yourpos_dev_pgdata`.
# It never touches any other container, volume or database, and it has nothing to do with customer machines.
#
# What it does, after you type the confirmation word:
#   1. docker compose down   (stops/removes the yourpos-dev container and network; volumes are kept by this step)
#   2. verifies that volume yourpos_dev_pgdata belongs to compose project yourpos-dev, then removes only that volume
# Afterwards run dev/bootstrap-dev-db.sh to get a fresh, migrated database.
#
# Usage: dev/reset-dev-db.sh        (interactive only; there is no non-interactive bypass)

set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
project="yourpos-dev"
volume="yourpos_dev_pgdata"
confirm_word="delete-dev-data"

compose=(docker compose -f "$script_dir/compose.dev.yaml")
if [[ -f "$script_dir/.env" ]]; then
    compose+=(--env-file "$script_dir/.env")
else
    # compose.dev.yaml requires the superuser password variable even for `down`; any value works here.
    export YOURPOS_DB_SUPERUSER_PASSWORD="unused-for-down"
fi

if [[ ! -t 0 ]]; then
    echo "ERROR: reset-dev-db.sh must be run interactively (it deletes data)." >&2
    exit 1
fi

cat <<EOF
This permanently deletes the YourPOS DEVELOPMENT database:
  compose project : $project
  docker volume   : $volume  (all dev data: schema, users, sales, ...)
Nothing else is touched.
EOF
read -r -p "Type '$confirm_word' to continue: " answer
if [[ "$answer" != "$confirm_word" ]]; then
    echo "Aborted; nothing was changed."
    exit 1
fi

"${compose[@]}" down

if docker volume inspect "$volume" >/dev/null 2>&1; then
    owner_project="$(docker volume inspect --format '{{ index .Labels "com.docker.compose.project" }}' "$volume")"
    if [[ "$owner_project" != "$project" ]]; then
        echo "ERROR: volume $volume is not owned by compose project $project (label: '${owner_project}'); refusing to delete it." >&2
        exit 1
    fi
    docker volume rm "$volume" >/dev/null
    echo "Removed volume $volume."
else
    echo "Volume $volume does not exist; nothing to delete."
fi

echo "Done. Run dev/bootstrap-dev-db.sh to create a fresh development database."
