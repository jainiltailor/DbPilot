# Case study: DbPilot on SupplyGrid

[SupplyGrid](https://github.com/jainiltailor/SupplyGrid) is my first portfolio project: an inventory and order API on SQL Server, built with Entity Framework Core. This is what DbPilot found when I pointed it at SupplyGrid with a real workload. Every number below is copied from those runs, on 25 December 2026. Nothing is estimated.

**In short:** SupplyGrid has no slow queries at its size. DbPilot named one cause, a key lookup on a three-row table, which is not worth fixing. The run counts showed something more useful, which no rule caught: the warehouse list is read once for every stock check. The migration check found three warnings and nothing that blocks, and it now runs in SupplyGrid's CI.

## How it was run

- **SupplyGrid:** `main` at commit `5cf6208`, started as a separate copy with `docker compose` on other ports, so my own copy was not touched. The copy and its data were removed afterwards.
- **SQL Server:** 2022 Developer Edition, 16.0.4335.5, with Query Store on, which is the default for new databases in SQL Server 2022.
- **Workload:** SupplyGrid's demo, then its load test at 100 stock checks and 10 reservations a second for 2 minutes. k6 sent 14,601 requests, and none failed.
- **Data afterwards:** 51 products, 3 warehouses, 151 stock levels, 1,210 reservations and 2,615 audit entries.
- **DbPilot:** 1.0.0-preview.1, connected as a read-only login with only `VIEW SERVER PERFORMANCE STATE` and `VIEW DATABASE STATE`. `dbpilot connect` passed all five checks, including "The login cannot change data or schema".

## Queries: nothing is slow

`dbpilot queries` found 23 queries. These are the busiest three, by total time:

| Query id | What it does | Runs | Total time | Average time | Average reads |
|---|---|---|---|---|---|
| 21 | Reads a product's stock levels | 11,974 | 1.35 s | 0.1 ms | 4 |
| 20 | Finds a product by id | 11,974 | 571 ms | 0.0 ms | 2 |
| 22 | Lists the warehouses | 11,974 | 466 ms | 0.0 ms | 8 |

Every one of the 23 queries averaged 0.1 ms or less. I ran `dbpilot explain` on the six busiest. Five use index seeks, or a scan of a table with a handful of rows, and DbPilot correctly reported no cause for them.

## The one cause: real, but not worth fixing

For query 22, `dbpilot explain` reported a **Medium** key lookup into `Warehouses`. The `IX_Warehouses_Code` index finds the rows but does not hold `Name`, so SQL Server goes back to the table for each of the three rows. That step is 52.2% of the plan's cost. The suggested fix is to add `INCLUDE (Name)` to that index.

The reading of the plan is right. The fix is not worth making: the whole plan's estimated cost is 0.007, and the query averages 0.04 ms (466 ms over 11,974 runs). I did not apply it, and did not measure it with `dbpilot prove`.

This shows a limit of DbPilot that I am keeping, and have documented. **A cause's severity is its share of one query's cost, not its share of the database's time.** So a Medium on a tiny query can be ignored. Which queries matter is answered by the ranking in `dbpilot queries`, and query 22 is a small part of a fast workload.

## What the ranking showed instead

Queries 20, 21 and 22 each ran 11,974 times, for 12,001 stock checks. So each stock check reads the warehouse list again, although SupplyGrid's three warehouses never change. Each stock check makes three queries, 20, 21 and 22, and caching the warehouse list in the API would remove one of them.

No DbPilot rule found this: it is about how often the application asks, not about how SQL Server answers. The run counts in the ranking made it visible.

## Migrations: three warnings, nothing blocks

SupplyGrid has 12 Entity Framework Core migrations. I scripted them the way a deployment applies them, with `dotnet ef migrations script --idempotent`, and ran `dbpilot migrations` on the result. It found 3 Medium risks and no High ones, so the check passes with the default `--fail-on high`:

| Line | Finding | Is it a problem for SupplyGrid? |
|---|---|---|
| 44 | Builds the unique index `IX_Products_Code` on `Products` offline, so writes to the table wait until it finishes | Not at 51 products. On a large table, run it at a quiet time, or use `ONLINE = ON` on Enterprise edition or Azure SQL |
| 252 | Fills the new `ExpiresAt` column on every row of `Reservations` | Expected after adding a column. On a large table, it should run in batches |
| 260 | Builds `IX_Reservations_Status_ExpiresAt` on `Reservations` offline | The same as line 44 |

All three are real risks on a large table, and none is a false alarm. The first time I ran this check, in task 9, it was wrong twice, and both were fixed in DbPilot before release:

- **A missed index build:** EF Core puts every migration in one script, and DbPilot treated a table created by an earlier migration as new, so its index build was not flagged. DbPilot now splits the script at each migration.
- **A false High:** the `ExpiresAt` backfill was rated High as an UPDATE without a WHERE. Filling a column the same migration just added is the normal pattern and loses no data, so it is now Medium.

**SupplyGrid's CI now runs this check** on every pull request, in a Migration check job, with DbPilot's ready-made GitHub Actions step. A dropped column or an UPDATE without a WHERE would now fail the pull request.

## What I take from it

SupplyGrid is small and well indexed, so DbPilot had little to fix, and I report that as it is. The sample shop database exists to show the full range of causes and the before-and-after proof: see [MEASURED_RESULTS.md](MEASURED_RESULTS.md). On a real project, the useful results were confirming that the busiest queries already use the right indexes, spotting a repeated read that only run counts reveal, and putting a migration gate in CI.

## To repeat it

1. Start SupplyGrid, and run its demo and load test, so Query Store has a workload.
2. Create a read-only login, as in [READ_ONLY_LOGIN.md](READ_ONLY_LOGIN.md).
3. Set `DBPILOT_CONNECTION`, then run `dbpilot connect`, `dbpilot queries` and `dbpilot explain <query id>`.
4. For the migrations, in the SupplyGrid folder:

```powershell
dotnet restore src/SupplyGrid.Api
dotnet tool restore
dotnet ef migrations script --idempotent --project src/SupplyGrid.Api --output migrations.sql
dbpilot migrations migrations.sql
```
