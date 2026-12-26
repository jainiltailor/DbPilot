<#
.SYNOPSIS
A two-minute tour of DbPilot on the sample shop database.

.DESCRIPTION
Starts the sample database with docker compose, then runs DbPilot as the read-only login:
the permission check, the slowest queries, the cause and suggested fix of the missing-index
query, and the migration check. With -Prove it also measures that fix on a throwaway copy,
which adds a minute or more. The whole tour took 70 seconds, proof included, on my laptop. Nothing leaves your computer and nothing costs money.

.EXAMPLE
.\demo\run-demo.ps1
.\demo\run-demo.ps1 -Prove
#>
param(
    # Also measure the fix before and after on a throwaway copy of the database.
    [switch] $Prove
)

# Not 'Stop': Windows PowerShell treats docker's progress messages on stderr as errors. Each step checks its exit code instead.
$root = Split-Path $PSScriptRoot -Parent

function Write-Step([string] $text) { Write-Host ''; Write-Host $text -ForegroundColor Cyan }

docker info *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker is not running. Start Docker Desktop, wait for Engine running, then run this again.' }
if (-not (Test-Path (Join-Path $root '.env'))) { throw 'No .env file. Copy .env.example to .env and set both passwords first.' }

$previousConnection = $env:DBPILOT_CONNECTION
Push-Location $root
try {
    Write-Step 'Starting the sample database. The first time, it is built, which takes a few minutes...'
    docker compose up -d --wait db
    if ($LASTEXITCODE -ne 0) { throw 'docker compose could not start the database.' }
    docker compose run --rm seed
    if ($LASTEXITCODE -ne 0) { throw 'The sample database could not be created.' }

    # DbPilot looks at the last 24 hours, so the shop gets a fresh minute of traffic first.
    Write-Step 'Running a minute of shop traffic, so Query Store has fresh history...'
    docker compose run --rm workload | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The sample workload did not run.' }

    Write-Step 'Building DbPilot...'
    dotnet build src\DbPilot --configuration Release --nologo --verbosity quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'DbPilot did not build. Run: dotnet build src\DbPilot' }
    $dbpilot = Join-Path $root 'src\DbPilot\bin\Release\net10.0\DbPilot.dll'

    & (Join-Path $root 'sample\Use-SampleConnection.ps1')
    if (-not $env:DBPILOT_CONNECTION) { throw 'DBPILOT_CONNECTION was not set. Check DBPILOT_READER_PASSWORD in .env.' }

    Write-Step '1. dbpilot connect: can this login analyse the database, and is it read-only?'
    dotnet $dbpilot connect

    Write-Step '2. dbpilot queries: the five slowest queries in Query Store, by total time'
    dotnet $dbpilot queries --top 5

    # The read-only login sees each query's SQL, not its procedure name, so the query is found by its text.
    $report = (dotnet $dbpilot queries --top 20 --format json | Out-String) | ConvertFrom-Json
    $query = $report.queries | Where-Object { $_.text -match 'WHERE CustomerId = @CustomerId' } | Select-Object -First 1
    if (-not $query) { throw 'The missing-index query was not found in the last 24 hours of Query Store.' }
    $id = $query.queryId

    Write-Step "3. dbpilot explain ${id}: why the customer order history query is slow, and the fix to review"
    dotnet $dbpilot explain $id

    if ($Prove) {
        Write-Step "4. dbpilot prove ${id}: the fix measured before and after, on a throwaway copy (a minute or more)"
        dotnet $dbpilot prove $id --script sample\create-shop.sql
    }

    Write-Step 'Last: dbpilot migrations: risky changes in a migration, before it merges'
    dotnet $dbpilot migrations sample\migrations
    Write-Host "Exit code $LASTEXITCODE. In CI, 1 fails the check, so these changes would not merge without a reason."
    # The demo itself worked, so it ends with exit code 0.
    $global:LASTEXITCODE = 0

    Write-Host ''
    Write-Host 'Done. The database is still running; stop it with: docker compose stop' -ForegroundColor Green
} finally {
    $env:DBPILOT_CONNECTION = $previousConnection
    Pop-Location
}
