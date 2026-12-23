# A read-only login for DbPilot

DbPilot only reads, and it should connect with a login that can only read, so that no mistake can ever change your database. `dbpilot connect` checks this and warns you if the login can change data or schema.

## What DbPilot needs

| Permission | Where | Why | Needed? |
|---|---|---|---|
| `VIEW DATABASE STATE` | The database you analyse | Reads Query Store, where SQL Server records how each query performed | Yes |
| `VIEW SERVER PERFORMANCE STATE` (SQL Server 2022) or `VIEW SERVER STATE` (2016 to 2019) | The server | Reads server-wide query statistics, used only when Query Store is off | Only if Query Store is off |

Neither permission lets the login read or change any table. DbPilot does not need `SELECT`, `INSERT`, `UPDATE`, `DELETE`, `EXECUTE` or any role such as `db_datareader` or `db_owner`.

## SQL Server

Run as an administrator, replacing the database name and the password:

```sql
USE [master];
CREATE LOGIN dbpilot_reader WITH PASSWORD = 'Use-A-Strong-Password-1';
GRANT VIEW SERVER PERFORMANCE STATE TO dbpilot_reader;  -- SQL Server 2016 to 2019: VIEW SERVER STATE

USE [YourDatabase];
CREATE USER dbpilot_reader FOR LOGIN dbpilot_reader;
GRANT VIEW DATABASE STATE TO dbpilot_reader;
```

## Azure SQL Database

Azure SQL Database has no server-level permissions, so everything is granted in the database itself. Connected to your database as an administrator:

```sql
CREATE USER dbpilot_reader WITH PASSWORD = 'Use-A-Strong-Password-1';
GRANT VIEW DATABASE STATE TO dbpilot_reader;
```

For a Microsoft Entra account or managed identity, use `CREATE USER [name] FROM EXTERNAL PROVIDER;` instead.

## Check it

```powershell
$env:DBPILOT_CONNECTION = 'Server=yourserver;Database=YourDatabase;User Id=dbpilot_reader;Password=...;Encrypt=True'
dbpilot connect
```

Setting the connection in `DBPILOT_CONNECTION` keeps the password out of your command history; `--connection` works too. `dbpilot connect` should end with **Ready**, and show **OK** for **Read-only login**.

The sample database in this repository creates this login for you: see [sample/README.md](../sample/README.md).
