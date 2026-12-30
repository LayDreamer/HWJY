#!/bin/bash
set -euo pipefail
umask 077
config=$(mktemp /dev/shm/hwjy-dump.XXXXXXXX)
trap 'rm -f -- "$config"' EXIT
printf '[client]\npassword=%s\n' "$(< /run/secrets/mysql_root)" > "$config"
exec_dump() {
  mysqldump --defaults-extra-file="$config" --protocol=socket --user=root --default-character-set=utf8mb4 \
   --no-tablespaces --single-transaction --no-create-db --skip-add-drop-table --skip-add-locks \
   --set-gtid-purged=OFF --hex-blob --databases admincore_host admincore_host_log
}
exec_dump
