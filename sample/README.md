# Sample shop database

`docker compose up` starts SQL Server 2022 and creates **ShopSample**, a homeware shop's database that DbPilot is tested against. It has realistic data, and five queries that are slow on purpose, each for a different reason DbPilot must find and explain.

Creating the database takes about three minutes the first time; after that it is kept in a Docker volume until `docker compose down -v`.

## Connecting

The sample creates **dbpilot_reader**, a read-only login set up as [docs/READ_ONLY_LOGIN.md](../docs/READ_ONLY_LOGIN.md) describes, with its password from `DBPILOT_READER_PASSWORD` in your `.env` file. To point DbPilot at it, in the DbPilot folder:

```powershell
.\sample\Use-SampleConnection.ps1
dbpilot connect
```

The administrator login is `sa`, at `127.0.0.1,14333`, with `MSSQL_SA_PASSWORD` from `.env`. DbPilot never needs it.

## Data

| Table | Rows | What it holds |
|---|---|---|
| Customers | 50,000 | Names, emails and cities across 12 UK cities |
| Products | 2,000 | Homeware in 10 categories, such as mugs, cushions and lamps |
| Orders | 400,000 | Two years of orders, numbered in date order. Only the last few weeks have open orders |
| OrderLines | about 1,000,000 | One to four products per order |

The values look random but are the same on every run, so tests and measurements can be repeated. Query Store is on, so SQL Server records how each query performs.

## The five slow queries

Each is a stored procedure in the `slow` schema. The cause is what SQL Server's own execution plan shows, checked when this sample was built.

| # | Procedure | Why it is slow | What the plan shows |
|---|---|---|---|
| 1 | `slow.CustomerOrderHistory @CustomerId` | **Missing index:** there is no index on `Orders.CustomerId` | A scan of all 400,000 orders, and SQL Server's own missing index suggestion |
| 2 | `slow.OrdersInMonth @Year, @Month` | **Function on a column:** `YEAR(OrderDate)` and `MONTH(OrderDate)` hide the column from its index | A scan of all orders, although `OrderDate` has an index |
| 3 | `slow.PendingOrders` | **Key lookup:** the `Status` index has no other columns, so each row is looked up again | An index seek followed by a key lookup for every row |
| 4 | `slow.FindCustomerByEmail @Email` | **Implicit conversion:** an `nvarchar` parameter is compared with the `varchar` `Email` column | A scan of the email index instead of a seek, with a conversion warning |
| 5 | `slow.OrdersShippedTo @CityPart` | **Leading wildcard:** `LIKE '%' + @CityPart + '%'` cannot use an index | A scan of all orders |

## The workload

Creating the database also runs `sample/workload.sql` once: 400 rounds of ordinary fast lookups, with the five slow queries mixed in as a shop's screens and reports would run them. Query Store is cleared before it, so it holds only the shop's own queries. To add fresh runs, for example a day later:

```powershell
docker compose run --rm workload
```

`dbpilot queries` then lists the five slow queries as its top five, whether ranked by duration, CPU or reads. A test checks this against a freshly created copy of the sample.
