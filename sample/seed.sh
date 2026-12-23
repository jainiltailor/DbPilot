#!/bin/bash
# Run by the seed service in compose.yaml: creates ShopSample once, and its read-only login every time.
set -euo pipefail

sqlcmd=/opt/mssql-tools18/bin/sqlcmd
exists=$("$sqlcmd" -C -S db -U sa -P "$MSSQL_SA_PASSWORD" -b -h -1 -W \
  -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name = 'ShopSample'")

if [ "$exists" = "1" ]; then
  echo "ShopSample already exists. Nothing changed."
else
  echo "Creating ShopSample with about 1.5 million rows. This takes about three minutes..."
  "$sqlcmd" -C -S db -U sa -P "$MSSQL_SA_PASSWORD" -b -i /sample/create-shop.sql
  # A first workload, so dbpilot queries has something to find straight away.
  "$sqlcmd" -C -S db -U sa -P "$MSSQL_SA_PASSWORD" -b -i /sample/workload.sql
fi

# Kept in step with .env, so a changed password takes effect on the next docker compose up.
"$sqlcmd" -C -S db -U sa -P "$MSSQL_SA_PASSWORD" -b -v ReaderPassword="$DBPILOT_READER_PASSWORD" -i /sample/create-reader.sql
