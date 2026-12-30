#!/bin/bash
set -euo pipefail
umask 077
if [[ ${1:-} == check ]]; then
  exec 3<>/dev/tcp/127.0.0.1/18010
  printf 'GET /health/ready HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n' >&3
  read -r line <&3
  [[ "$line" == *" 200 "* ]]
  exit
fi
for key in app log jwt; do
  [[ $(<"/run/secrets/$key") =~ ^[a-f0-9]{64}$ ]]
done
export ADMINCORE_CONFIGCENTER_PATH=/tmp/config
mkdir -p /tmp/config
cp /config/*.json /tmp/config/
if [[ ${1:-} == --worker ]]; then
  printf '{"AppConfig":{"IdGenerator":{"WorkerId":2}}}' >/tmp/config/worker.Development.json
fi
printf '{"JwtConfig":{"securityKey":"%s"},"AppConfig":{"defaultPassword":"%s"}}' "$(< /run/secrets/jwt)" "$(head -c 16 /dev/urandom | od -An -tx1 | tr -d ' ')" >/tmp/config/zz.Development.json
export DbConfig__ConnectionString="Server=$DB_HOST;Port=$DB_PORT;Database=admincore_host;User ID=hwjy_app;Password=$(< /run/secrets/app);SslMode=Required;MinimumPoolSize=1"
export DbConfig__Dbs__0__ConnectionString="Server=$DB_HOST;Port=$DB_PORT;Database=admincore_host_log;User ID=hwjy_log;Password=$(< /run/secrets/log);SslMode=Required;MinimumPoolSize=1"
exec dotnet ZhonTai.Admin.Host.dll "$@"
