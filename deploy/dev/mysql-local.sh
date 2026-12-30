#!/usr/bin/env bash
set -euo pipefail
# Do not report ready while the entrypoint runs the temporary init server.
[[ $(</proc/1/comm) == mysqld ]]
umask 077
config=$(mktemp /dev/shm/hwjy-client.XXXXXXXX)
trap 'rm -f -- "$config"' EXIT
value=$(</run/secrets/mysql_root)
[[ $value =~ ^[0-9a-f]{64}$ ]]
printf '[client]\npassword=%s\n' "$value" > "$config"
unset value
MYSQL_HISTFILE=/dev/null mysql --defaults-extra-file="$config" --protocol=socket --user=root --default-character-set=utf8mb4 "$@"
