# Demo

`.\demo\run-demo.ps1` is a tour of DbPilot on the sample shop database. It starts the database with `docker compose`, runs a minute of shop traffic so Query Store has fresh history, then runs each command as the read-only login `dbpilot_reader`. With `-Prove`, it also measures the suggested fix on a throwaway copy.

```powershell
Copy-Item .env.example .env   # then set both passwords in .env
.\demo\run-demo.ps1 -Prove
```

You need Docker Desktop and the .NET 10 SDK. Nothing leaves your computer and nothing costs money.

## Output

This is a real run, on 25 December 2026, on my laptop. It took 70 seconds, including the throwaway copy. Times depend on the machine; logical reads do not.

```text
1. dbpilot connect: can this login analyse the database, and is it read-only?
Connected to 127.0.0.1,14333, database ShopSample, as dbpilot_reader.

OK       SQL Server version
         16.0.4335.5, Developer Edition (64-bit).
OK       Query statistics
         The login can read query statistics in ShopSample.
OK       Query Store
         On (READ_WRITE), so DbPilot can see each query's history.
OK       Server statistics
         The login can read server-wide query statistics.
OK       Read-only login
         The login cannot change data or schema.

Ready: DbPilot can analyse ShopSample.

2. dbpilot queries: the five slowest queries in Query Store, by total time
Slowest queries in ShopSample over the last 24 hours, by total duration:

+--------------------------------------------------------------------------------------------------------------------------------------------------------------+
| # | Query id | Total time | Runs | Avg time |     CPU | Avg reads | Query                                                                                    |
|---+----------+------------+------+----------+---------+-----------+------------------------------------------------------------------------------------------|
| 1 |        9 |     1.18 s |   40 |    30 ms | 16.43 s |     6,831 | SELECT COUNT(*) AS Orders FROM dbo.Orders WHERE ShippingCity LIKE N'%' + @CityPart +...  |
| 2 |        5 |     404 ms |   40 |    10 ms |  1.40 s |     6,831 | SELECT OrderId, OrderDate, Status, Total FROM dbo.Orders WHERE CustomerId = @Customer... |
| 3 |        6 |     396 ms |   40 |    10 ms |  3.97 s |     6,831 | SELECT COUNT(*) AS Orders, SUM(Total) AS Revenue FROM dbo.Orders WHERE YEAR(OrderDate... |
| 4 |        8 |     240 ms |   40 |     6 ms |  238 ms |       269 | SELECT CustomerId, FirstName, LastName, City FROM dbo.Customers WHERE Email = @Email     |
| 5 |        7 |     205 ms |  200 |     1 ms |  204 ms |     1,315 | SELECT OrderId, CustomerId, OrderDate, ShippingCity, Total FROM dbo.Orders WHERE Stat... |
+--------------------------------------------------------------------------------------------------------------------------------------------------------------+

5 of 9 queries. Explain one with: dbpilot explain <query id>

3. dbpilot explain 5: why the customer order history query is slow, and the fix to review
Query 5 in ShopSample: SELECT OrderId, OrderDate, Status, Total FROM dbo.Orders WHERE CustomerId = @CustomerId ORDER BY...
Plan 5, its only plan. Estimated cost 4.921.

Costliest steps:
+----------------------------------------------------------------------------------------------------------------------------------+
| Step | Operator             | On                                        | Share of cost | Est. rows | Est. rows read | Est. runs |
|------+----------------------+-------------------------------------------+---------------+-----------+----------------+-----------|
|    2 | Clustered Index Scan | dbo.Orders (PK__Orders__C3905BCF6171E13E) |         98.7% |       8.1 |        400,000 |         1 |
|    1 | Parallelism          | -                                         |          1.1% |       8.1 |              - |         1 |
|    0 | Sort                 | -                                         |          0.2% |       8.1 |              - |         1 |
+----------------------------------------------------------------------------------------------------------------------------------+

Cause:

1. [High] Missing index on dbo.Orders (CustomerId) (step 2)
   No index on dbo.Orders starts with CustomerId, so SQL Server reads far more of the table than it needs to find the rows. SQL Server estimates an index on
CustomerId would cut this query's cost by about 99%.

   Suggested fix, not applied. Review it before running it yourself:
     CREATE NONCLUSTERED INDEX IX_Orders_CustomerId
         ON dbo.Orders (CustomerId);
   Lets SQL Server go straight to the rows for each CustomerId instead of reading the table. Every index makes inserts and updates on dbo.Orders a little slower
and takes space, so add it only if this query matters.

Estimates come from the plan SQL Server chose; Est. rows are per run.

4. dbpilot prove 5: the fix measured before and after, on a throwaway copy (a minute or more)
Starting a throwaway SQL Server (mcr.microsoft.com/mssql/server:2022-latest) in Docker...
Building the copy from create-shop.sql...
Measuring query 5 before the fix, 10 runs...
Applying the fix to the copy...
Measuring after the fix, 10 runs...
Removing the copy...
Proof for query 5 in ShopSample, on a throwaway copy from create-shop.sql.
Cause: [High] Missing index on dbo.Orders (CustomerId)
Fix, applied to the copy only:
  CREATE NONCLUSTERED INDEX IX_Orders_CustomerId
      ON dbo.Orders (CustomerId);

+---------------------------------------------------------------------------------+
|                         |             Before |              After |      Change |
|-------------------------+--------------------+--------------------+-------------|
| Time, median of 10 runs |            8.02 ms |            1.09 ms |  86% faster |
| Fastest to slowest run  | 7.63 ms to 8.36 ms | 1.00 ms to 1.48 ms |             |
| Logical reads per run   |              6,831 |                 15 | 99.7% fewer |
+---------------------------------------------------------------------------------+

After the fix, SQL Server's plan no longer shows this cause.
The copy has been removed. Nothing was changed in ShopSample.
Times are on this machine with a warm cache; logical reads are 8 KB pages and do not depend on the machine.

Last: dbpilot migrations: risky changes in a migration, before it merges
Migration check of sample\migrations
+--------------------------------------------------------------------------------------------------------------------------------------------------------------+
| Risk          | Where        | Change                                                        | Advice                                                        |
|---------------+--------------+---------------------------------------------------------------+---------------------------------------------------------------|
| High          | risky.sql:17 | Adds column Channel to dbo.Orders as NOT NULL, without a      | This fails on a table that has rows. Add a DEFAULT, or add    |
|               |              | default.                                                      | the column as NULL, fill it, then make it NOT NULL.           |
| High          | risky.sql:18 | Drops column City from dbo.Customers, and its data.           | Running code that still reads the column fails as soon as     |
|               |              |                                                               | this runs. Release code that no longer uses it first, then    |
|               |              |                                                               | drop it in a later migration.                                 |
| High          | risky.sql:19 | Drops table dbo.OldInvoices and all of its data.              | Check nothing still uses it and its data is backed up or no   |
|               |              |                                                               | longer needed. Safer: stop using it in one release, drop it   |
|               |              |                                                               | in a later one.                                               |
| High          | risky.sql:20 | Renames column dbo.Orders.Total to OrderTotal.                | Code and queries that use the old name fail as soon as this   |
|               |              |                                                               | runs. Add the new name alongside the old one, move the code   |
|               |              |                                                               | over, then remove the old one.                                |
| Medium        | risky.sql:21 | Builds index IX_Orders_Total on dbo.Orders offline, so writes | On a big table, run it at a quiet time, or add WITH (ONLINE = |
|               |              | to the table wait until it finishes.                          | ON), which needs Enterprise edition or Azure SQL.             |
| Medium        | risky.sql:22 | Fills new column IsGift on every row of dbo.Orders.           | Expected after adding a column. On a big table, run it in     |
|               |              |                                                               | batches so it does not hold locks for long.                   |
| High          | risky.sql:23 | Updates every row of dbo.Orders: there is no WHERE.           | If every row is meant, say so in a comment and run it in      |
|               |              |                                                               | batches on a big table. Otherwise add the WHERE.              |
| High          | risky.sql:24 | Deletes every row of dbo.OrderLines: there is no WHERE.       | If every row is meant, say so in a comment and run it in      |
|               |              |                                                               | batches on a big table. Otherwise add the WHERE.              |
| High, allowed | risky.sql:29 | Drops table dbo.OldCoupons and all of its data.               | Allowed: OldCoupons has been empty and unused since March.    |
+--------------------------------------------------------------------------------------------------------------------------------------------------------------+
8 risky changes in 1 file: 6 high, 2 medium, 0 low. 1 more was allowed by a dbpilot-allow marker.
Result: fails. 6 changes block the merge (--fail-on high: high risk blocks).
Exit code 1. In CI, 1 fails the check, so these changes would not merge without a reason.

Done. The database is still running; stop it with: docker compose stop
```

## What it shows

1. **`connect`:** the login can read Query Store and server statistics, and cannot change data or schema.
2. **`queries`:** all five of the sample's deliberately slow queries are the top five, by total time.
3. **`explain`:** the customer order history query scans all 400,000 orders, because no index starts with `CustomerId`. DbPilot rates it High and suggests the index as SQL to review, without running it.
4. **`prove`:** on a throwaway copy, the index cuts the query from 6,831 to 15 logical reads per run. The copy is removed and the real database is unchanged.
5. **`migrations`:** the sample migration has six high-risk changes, so the check fails with exit code 1, as it would in CI. One more is allowed by a `-- dbpilot-allow:` comment that gives the reason.
