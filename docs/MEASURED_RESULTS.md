# Measured results

These are the results of `dbpilot prove` on the sample shop database, copied from real runs. Nothing here is estimated.

- **When:** 23 December 2026, 20:40 to 20:46 UTC
- **DbPilot:** 0.1.0 plus the unreleased `prove` command, built from the `feature/8-before-and-after-proof` branch
- **Copy:** built from `sample/create-shop.sql` in `mcr.microsoft.com/mssql/server:2022-latest`, on Docker Desktop (16 CPUs, 6.7 GB of memory) on a Windows 11 laptop
- **Method:** one warm-up run, then 10 runs before and 10 after the fix. Time is the median of the 10; logical reads are per run

To repeat them, start the sample (`docker compose up -d`), run `.\sample\Use-SampleConnection.ps1`, then `dbpilot prove <query id> --script sample\create-shop.sql`.

## Results

| Query | Cause | Fix | Logical reads per run | Median time |
|---|---|---|--:|--:|
| Customer order history | Missing index on `dbo.Orders (CustomerId)` | `CREATE NONCLUSTERED INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId)` | 6,831 → 15 (99.7% fewer) | 20.4 ms → 3.38 ms (83% faster) |
| Pending orders | Key lookup into `dbo.Orders`, about 411 times | `IX_Orders_Status` rebuilt with `INCLUDE (CustomerId, OrderDate, ShippingCity, Total)` | 1,272 → 7 (99% fewer) | 5.33 ms → 4.83 ms (9.4% faster) |
| Find a customer by email | Implicit conversion of `dbo.Customers.Email` to `nvarchar(200)` | `@Email` declared with the column's own type, `varchar(200)` | 269 → 5 (98% fewer) | 16.2 ms → 3.39 ms (79% faster) |

In all three, SQL Server's plan after the fix no longer showed the cause.

Fastest and slowest of the 10 runs:

| Query | Before | After |
|---|--:|--:|
| Customer order history | 19.5 ms to 22.5 ms | 3.10 ms to 3.88 ms |
| Pending orders | 5.12 ms to 6.20 ms | 4.49 ms to 6.12 ms |
| Find a customer by email | 15.8 ms to 18.9 ms | 3.10 ms to 3.78 ms |

## What the numbers say

- **Logical reads are the main evidence.** They count the 8 KB pages each run read and do not depend on the machine, so they would be the same on a server.
- **Times depend on the machine and the cache.** These are on a laptop with a warm cache. During an earlier run, while Docker was also running other projects' containers, the pending orders query took 22.0 ms before and 5.63 ms after; on the quiet machine above it was 5.33 ms and 4.83 ms.
- **The pending orders fix saves reads more than time here.** The query returns all 411 pending orders, and sending those rows takes most of its time, so removing 1,265 page reads saves only about half a millisecond. With more pending orders, or a busier server, the saving would grow; that has not been measured.

## Not measured

Two of the five sample queries are not here, because their fixes rewrite the query itself, and `dbpilot prove` only measures index changes and parameter types:

- **Orders in a month:** `YEAR(OrderDate)` and `MONTH(OrderDate)` rewritten as a date range
- **Orders shipped to a city:** the leading wildcard removed, which also changes the results
