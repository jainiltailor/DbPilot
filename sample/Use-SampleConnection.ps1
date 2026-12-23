# Points DbPilot at the sample database as dbpilot_reader, for this PowerShell window only.
# Run it from the DbPilot folder after docker compose up:  .\sample\Use-SampleConnection.ps1
# The password is read from .env and never printed.

$envFile = Join-Path $PSScriptRoot '..\.env'
if (-not (Test-Path $envFile)) { Write-Host 'No .env file. Copy .env.example to .env and set the passwords first.'; return }

$line = Get-Content $envFile | Where-Object { $_ -match '^DBPILOT_READER_PASSWORD=' } | Select-Object -First 1
$password = if ($line) { $line.Substring('DBPILOT_READER_PASSWORD='.Length).Trim() } else { '' }
if (-not $password) { Write-Host 'DBPILOT_READER_PASSWORD is not set in .env.'; return }

$env:DBPILOT_CONNECTION = "Server=127.0.0.1,14333;Database=ShopSample;User Id=dbpilot_reader;Password=$password;TrustServerCertificate=True"
Write-Host 'DBPILOT_CONNECTION now points at ShopSample as dbpilot_reader, in this window only. Try: dbpilot connect'
